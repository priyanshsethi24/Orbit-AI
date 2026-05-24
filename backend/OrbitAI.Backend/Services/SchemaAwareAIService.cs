using Azure.AI.OpenAI;
using Azure;
using System.Text.Json;
using System.Security.Claims;
using System.Security;

namespace OrbitAI.Backend.Services
{
    public interface ISchemaAwareAIService
    {
        Task<AIQueryResult> ProcessQueryAsync(string question, ClaimsPrincipal user, string? sessionId = null);
        Task<List<string>> GetSuggestedQueriesAsync(string context);
    }

    public class SchemaAwareAIService : ISchemaAwareAIService
    {
        private readonly OpenAIClient _openAIClient;
        private readonly ISecureSQLService _sqlService;
        private readonly IRBACService _rbacService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<SchemaAwareAIService> _logger;
        private readonly string _deploymentName;
        private readonly DatabaseSchema _schema;

        public SchemaAwareAIService(
            IConfiguration configuration,
            ISecureSQLService sqlService,
            IRBACService rbacService,
            ILogger<SchemaAwareAIService> logger)
        {
            _configuration = configuration;
            _sqlService = sqlService;
            _rbacService = rbacService;
            _logger = logger;

            var endpoint = Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT") ?? 
                          throw new InvalidOperationException("AZURE_OPENAI_ENDPOINT required");
            var apiKey = Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY") ?? 
                        throw new InvalidOperationException("AZURE_OPENAI_API_KEY required");
            _deploymentName = Environment.GetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT") ?? "chartered-orbit-ai";

            _openAIClient = new OpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
            _schema = new DatabaseSchema();
        }

        public async Task<AIQueryResult> ProcessQueryAsync(string question, ClaimsPrincipal user, string? sessionId = null)
        {
            try
            {
                // Validate user permissions
                if (!await _rbacService.HasPermissionAsync(user, "data", "read"))
                {
                    return new AIQueryResult
                    {
                        Success = false,
                        Message = "Insufficient permissions to access data",
                        RequiresAuth = true
                    };
                }

                // Generate SQL with schema awareness
                var sqlQuery = await GenerateSchemaAwareSQL(question, user);
                
                // Validate and sanitize SQL
                var safeSql = await _sqlService.ValidateAndSanitizeSQL(sqlQuery);
                
                // Apply RBAC filters
                var filteredSql = _rbacService.ApplyDataFilters(safeSql, user);

                // Execute query (implementation depends on your data access layer)
                var results = await ExecuteQueryAsync(filteredSql);
                
                // Generate natural language response
                var aiOverview = await GenerateResponseAsync(question, results);
                
                // Generate follow-up suggestions
                var suggestions = await GetSuggestedQueriesAsync($"{question}|{results.Count} results");

                return new AIQueryResult
                {
                    Success = true,
                    Question = question,
                    SqlQuery = filteredSql,
                    Results = results,
                    AiOverview = aiOverview,
                    FollowUpQuestions = suggestions,
                    ResultCount = results.Count
                };
            }
            catch (SecurityException ex)
            {
                _logger.LogWarning("Security violation: {Message}", ex.Message);
                return new AIQueryResult
                {
                    Success = false,
                    Message = "Query contains unsafe operations",
                    RequiresAuth = false
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing AI query");
                return new AIQueryResult
                {
                    Success = false,
                    Message = "An error occurred processing your request"
                };
            }
        }

        private async Task<string> GenerateSchemaAwareSQL(string question, ClaimsPrincipal user)
        {
            var userRole = user.FindFirst(ClaimTypes.Role)?.Value ?? "User";
            var schemaContext = _schema.GetContextForRole(userRole);
            
            var prompt = $@"
You are an expert PostgreSQL query generator for the Chartered ERP Vehicle Management System.

DATABASE SCHEMA:
{schemaContext}

BUSINESS RULES:
- All queries must include tenant_id filtering
- Use proper JOINs for related data
- Apply appropriate date filters for time-based queries
- Consider document status (active/inactive) in results

USER CONTEXT:
- Role: {userRole}
- Permissions: {await GetUserPermissionsAsync(user)}

QUESTION: {question}

Generate a safe PostgreSQL SELECT query that:
1. Answers the user's question accurately
2. Follows security best practices
3. Uses only allowed tables and columns
4. Includes proper error handling

Return only the SQL query without explanations.
";

            var response = await CallOpenAIAsync(prompt, maxTokens: 500, temperature: 0.1f);
            return ExtractSQLFromResponse(response);
        }

        private async Task<string> CallOpenAIAsync(string prompt, int maxTokens = 800, float temperature = 0.1f)
        {
            var chatCompletionsOptions = new ChatCompletionsOptions()
            {
                DeploymentName = _deploymentName,
                Messages =
                {
                    new ChatRequestSystemMessage("You are a PostgreSQL expert specializing in ERP systems. Generate only safe, valid SQL queries."),
                    new ChatRequestUserMessage(prompt)
                },
                MaxTokens = maxTokens,
                Temperature = temperature
            };

            var response = await _openAIClient.GetChatCompletionsAsync(chatCompletionsOptions);
            return response.Value.Choices[0].Message.Content.Trim();
        }

        private string ExtractSQLFromResponse(string response)
        {
            // Remove markdown formatting and extract SQL
            var lines = response.Split('\n');
            var sqlLines = new List<string>();
            bool inSqlBlock = false;

            foreach (var line in lines)
            {
                if (line.Trim().StartsWith("```sql", StringComparison.OrdinalIgnoreCase))
                {
                    inSqlBlock = true;
                    continue;
                }
                if (line.Trim() == "```" && inSqlBlock)
                {
                    break;
                }
                if (inSqlBlock || line.Trim().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                {
                    sqlLines.Add(line);
                    if (!inSqlBlock && line.Trim().EndsWith(";"))
                        break;
                }
            }

            return sqlLines.Any() ? string.Join("\n", sqlLines).Trim() : response.Trim();
        }

        private async Task<List<Dictionary<string, object>>> ExecuteQueryAsync(string sqlQuery)
        {
            // This would integrate with your existing database service
            // For now, returning empty list as placeholder
            return new List<Dictionary<string, object>>();
        }

        private async Task<string> GenerateResponseAsync(string question, List<Dictionary<string, object>> results)
        {
            var resultSummary = results.Count > 0 ? 
                JsonSerializer.Serialize(results.Take(3)) : "No results found";

            var prompt = $@"
Based on the user's question and query results, provide a clear, concise summary.

Question: {question}
Results Count: {results.Count}
Sample Data: {resultSummary}

Provide a natural language response that:
1. Directly answers the user's question
2. Mentions the total count of results
3. Highlights key insights from the data
4. Uses business-friendly language

Keep the response under 100 words.
";

            return await CallOpenAIAsync(prompt, maxTokens: 200, temperature: 0.3f);
        }

        public async Task<List<string>> GetSuggestedQueriesAsync(string context)
        {
            var prompt = $@"
Based on this context: {context}

Generate 4 relevant follow-up questions for a vehicle management system that would provide additional insights.

Focus on:
- Document expiry tracking
- Compliance monitoring  
- Fleet analytics
- Cost analysis

Return only the questions, one per line.
";

            var response = await CallOpenAIAsync(prompt, maxTokens: 300, temperature: 0.5f);
            return response.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                          .Take(4)
                          .Select(q => q.Trim().TrimStart('-', '*', '1', '2', '3', '4', '.', ' '))
                          .Where(q => q.Length > 10)
                          .ToList();
        }

        private Task<string> GetUserPermissionsAsync(ClaimsPrincipal user)
        {
            var role = user.FindFirst(ClaimTypes.Role)?.Value ?? "User";
            var permissions = new Dictionary<string, string[]>
            {
                ["Admin"] = new[] { "Full access to all data", "Export capabilities", "Analytics access" },
                ["Manager"] = new[] { "Branch-level data access", "Limited export", "Branch analytics" },
                ["User"] = new[] { "Own data access", "Basic queries" },
                ["Viewer"] = new[] { "Read-only access", "Limited data visibility" }
            };

            var result = permissions.TryGetValue(role, out var perms) ? 
                string.Join(", ", perms) : "Limited access";
            return Task.FromResult(result);
        }
    }

    public class AIQueryResult
    {
        public bool Success { get; set; }
        public string Question { get; set; } = "";
        public string SqlQuery { get; set; } = "";
        public List<Dictionary<string, object>> Results { get; set; } = new();
        public string AiOverview { get; set; } = "";
        public List<string> FollowUpQuestions { get; set; } = new();
        public int ResultCount { get; set; }
        public string Message { get; set; } = "";
        public bool RequiresAuth { get; set; }
    }

    public class DatabaseSchema
    {
        private readonly Dictionary<string, TableSchema> _tables;

        public DatabaseSchema()
        {
            _tables = new Dictionary<string, TableSchema>
            {
                ["vehicle_registration"] = new TableSchema
                {
                    Name = "vehicle_registration",
                    Description = "Vehicle registration details",
                    Columns = new[]
                    {
                        "id (uuid)", "registration_no (varchar)", "chassis_number (varchar)",
                        "engine_number (varchar)", "vehicle_type (uuid)", "manufacturer (uuid)",
                        "model (varchar)", "registration_date (timestamp)", "status (text)"
                    }
                },
                ["insurance"] = new TableSchema
                {
                    Name = "insurance",
                    Description = "Vehicle insurance policies",
                    Columns = new[]
                    {
                        "id (uuid)", "vehicle_id (uuid)", "policy_no (varchar)",
                        "start_date (timestamp)", "end_date (timestamp)", "status (text)"
                    }
                }
                // Add other tables as needed
            };
        }

        public string GetContextForRole(string role)
        {
            var allowedTables = role.ToLower() switch
            {
                "admin" => _tables.Keys.ToList(),
                "manager" => new[] { "vehicle_registration", "insurance", "fitness", "permit", "puc" }.ToList(),
                "user" => new[] { "vehicle_registration", "insurance" }.ToList(),
                _ => new[] { "vehicle_registration" }.ToList()
            };

            var context = "AVAILABLE TABLES:\n";
            foreach (var tableName in allowedTables)
            {
                if (_tables.TryGetValue(tableName, out var table))
                {
                    context += $"- {table.Name}: {table.Description}\n";
                    context += $"  Columns: {string.Join(", ", table.Columns)}\n\n";
                }
            }

            return context;
        }
    }

    public class TableSchema
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string[] Columns { get; set; } = Array.Empty<string>();
    }
}