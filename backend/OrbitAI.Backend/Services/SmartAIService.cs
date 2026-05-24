using Azure.AI.OpenAI;
using Azure;
using Npgsql;
using System.Text.Json;

namespace OrbitAI.Backend.Services
{
    public interface ISmartAIService
    {
        Task<string> ProcessIntelligentQueryAsync(string question);
    }

    public class SmartAIService : ISmartAIService
    {
        private readonly string _connectionString;
        private readonly OpenAIClient _openAIClient;
        private readonly string _deploymentName;

        public SmartAIService(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection") ?? "";
            
            var endpoint = configuration["AzureOpenAI:Endpoint"] ?? "";
            var apiKey = configuration["AzureOpenAI:ApiKey"] ?? "";
            _deploymentName = configuration["AzureOpenAI:DeploymentName"] ?? "chartered-orbit-ai";
            
            _openAIClient = new OpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
        }

        public async Task<string> ProcessIntelligentQueryAsync(string question)
        {
            try
            {
                // Use intelligent query generation
                return await ProcessIntelligentQuery(question);
            }
            catch (Exception ex)
            {
                return JsonSerializer.Serialize(new {
                    answer = "Sorry, I am not able to answer this question. Please ask again.",
                    hasQuery = false,
                    hasData = false
                });
            }
        }

        private async Task<string> ProcessIntelligentQuery(string question)
        {
            // Generate SQL using AI
            string sqlQuery = await GenerateDynamicSQL(question);
            
            if (string.IsNullOrEmpty(sqlQuery))
            {
                return JsonSerializer.Serialize(new {
                    answer = "Sorry, I am not able to answer this question. Please ask again.",
                    hasQuery = false,
                    hasData = false
                });
            }
            
            // Execute query
            var results = await GetTableDataAsync(sqlQuery);
            
            // Generate natural language response
            var answer = await GenerateNLResponse(question, sqlQuery, results);
            
            return JsonSerializer.Serialize(new {
                answer = answer,
                hasQuery = true,
                sqlQuery = sqlQuery,
                hasData = results.Count > 0,
                count = results.Count,
                tableData = results.Take(10).ToList()
            });
        }
        
        private async Task<string> GenerateDynamicSQL(string question)
        {
            var schema = GetDatabaseSchema();
            return await GenerateSQLQueryAsync(question, schema);
        }
        

        
        private async Task<string> GenerateNLResponse(string question, string sqlQuery, List<Dictionary<string, object>> results)
        {
            var prompt = $@"
User asked: {question}
SQL query executed: {sqlQuery}
Query results: {JsonSerializer.Serialize(results.Take(5))}
Total records: {results.Count}

Generate a natural language response explaining the results in a conversational way.";

            var options = new ChatCompletionsOptions()
            {
                DeploymentName = _deploymentName,
                Messages = {
                    new ChatRequestSystemMessage("You are Orbit AI assistant. Provide clear, conversational responses about ERP data."),
                    new ChatRequestUserMessage(prompt)
                },
                MaxTokens = 200,
                Temperature = 0.3f
            };

            var response = await _openAIClient.GetChatCompletionsAsync(options);
            return response.Value.Choices[0].Message.Content.Trim();
        }



        private string GetDatabaseSchema()
        {
            return @"You are Orbit AI for Chartered ERP Vehicle Management System.

## COMPLETE DATABASE SCHEMA:
vehicle_registration: id (UUID, PK), registration_number, vehicle_type, rto_status, current_status, status, branch
permit: id (UUID, PK), vehicle_id (UUID), permit_no, permit_type, permit_sub_type, start_date, end_date, status, receipt_amount, receipt_no, note, document_path, aitp_applicable, authorization_applicable, branch
fitness: id (UUID, PK), vehicle_id (UUID), fitness_no, start_date, end_date, status, receipt_amount, receipt_no, note, document_path, branch
insurance: id (UUID, PK), vehicle_id (UUID), agent_name, policy_no, start_date, end_date, insurance_type, net_premium_amount, gross_premium_amount, idv_vehicle, total_idv, od_premium, tp_premium, ncb, note, document_path, branch
puc: id (UUID, PK), vehicle_id (UUID), puc_no, start_date, end_date, status, receipt_amount, receipt_no, note, document_path, branch
mvtax: id (UUID, PK), vehicle_id (UUID), mvtax_no, mvtax_type, start_date, end_date, status, receipt_amount, receipt_no, note, document_path, branch
aitp_detail: id (UUID, PK), vehicle_id (UUID), aitp_no, start_date, end_date, status, receipt_amount, receipt_no, note, document_path, permit_id, branch
authorization_detail: id (UUID, PK), vehicle_id (UUID), authorization_no, start_date, end_date, status, receipt_amount, receipt_no, note, document_path, aitp_id, permit_id, branch
expiry_details: id (UUID, PK), vehicle_id (UUID), document_code, document_name, document_reference_id, start_date, end_date, agent_client_name, status
client_contract: id (UUID, PK), client_name, contract_no, start_date, end_date, branch
country: id, name, short_name, telephone_code, code
state: id, name, state_short_name, country_id, state_type, code
district: id, name, short_name, state_id, country_id, code
city: id, name, short_name, pin_code, district_id, state_id, country_id
static_master_group: id, group_name, manage_by_user
static_general_master: id, master_group_id, value, code, addvalue2, addvalue3, addvalue4, addvalue5, activestatus, order_by

## BRANCH MAPPINGS:
Assam: '4ed2f572-a580-11ef-b864-0242ac120002'
Arunachal Pradesh: '7f485117-862c-4205-bb82-b3454657874e'
Gujarat: '4ed2f496-a580-11ef-b864-0242ac120002'
Madhya Pradesh: '40a73ab8-7cb2-11ef-b864-0242ac120002'
Odisha: '4ed2f61c-a580-11ef-b864-0242ac120002'

## ACTIVE COUNT PATTERN:
For questions asking 'How many active certificates/vehicles/records are there?' use this exact pattern:

SELECT COUNT(*) AS activecount
FROM [table_name] [table_alias]
JOIN vehicle_registration v ON v.id = [table_alias].vehicle_id
WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2')
  AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002')
  AND (:from_date IS NULL OR [table_alias].start_date >= :from_date)
  AND (:to_date IS NULL OR [table_alias].start_date <= :to_date)
  AND [table_alias].branch = ANY(:branch_ids)
  AND LOWER([table_alias].status) = 'active';

## ACTIVE COUNT DETECTION:
Detect active count questions by these KEYWORDS and PATTERNS:

### KEYWORDS:
- 'how many active'
- 'count active' / 'count of active'
- 'total active' / 'total number of active'
- 'show active' / 'display active'
- 'active count' / 'number of active'
- 'how much active' / 'what is active'

### DOCUMENT TYPES (any combination):
- certificates, records, documents, entries, items
- insurance, fitness, permit, puc, mvtax, aitp, authorization
- vehicles, policies, registrations

### TIME PERIODS (optional):
- this/current/last/next + week/month/year
- specific dates, ranges, periods
- 'right now', 'currently', 'at present'

### EXAMPLES OF SIMILAR QUESTIONS:
- 'What is the active count of insurance?'
- 'Give me total active fitness records'
- 'Active permit count for this month'
- 'How much active PUC we have?'
- 'Show me active vehicle registrations'
- 'Count of active documents in system'
- 'What are active insurance numbers?'
- 'Display active certificate count'

### PATTERN MATCHING:
IF question contains:
- (active + count/number/total/how many) AND (document type)
- THEN use ACTIVE COUNT pattern

## DATE HANDLING RULES:
When user mentions time periods, set :from_date and :to_date parameters:

### WEEKLY PATTERNS:
- 'this week' / 'current week' -> Monday to Sunday of current week
- 'last week' / 'previous week' -> Monday to Sunday of previous week
- 'next week' -> Monday to Sunday of next week
- 'from Monday to Sunday' -> Current week range

### MONTHLY PATTERNS:
- 'this month' / 'current month' -> 1st to last day of current month
- 'last month' / 'previous month' -> 1st to last day of previous month
- 'next month' -> 1st to last day of next month

### YEARLY PATTERNS:
- 'this year' / 'year 2024' -> 1st Jan to 31st Dec of specified year
- 'last year' -> 1st Jan to 31st Dec of previous year

### IMPLEMENTATION:
Use DATE_TRUNC functions to calculate proper ranges:
- Week: DATE_TRUNC('week', CURRENT_DATE) to DATE_TRUNC('week', CURRENT_DATE) + INTERVAL '1 week'
- Month: DATE_TRUNC('month', CURRENT_DATE) to DATE_TRUNC('month', CURRENT_DATE) + INTERVAL '1 month'
- Year: DATE_TRUNC('year', CURRENT_DATE) to DATE_TRUNC('year', CURRENT_DATE) + INTERVAL '1 year'

## MANDATORY TABLE MAPPINGS WITH EXAMPLES:

**How many active certificate in mv tax** -> USE mvtax table:
SELECT COUNT(*) AS activecount FROM mvtax m JOIN vehicle_registration v ON v.id = m.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(m.status) = 'active';

**How many active aitp certificate** -> USE aitp_detail table:
SELECT COUNT(*) AS activecount FROM aitp_detail a JOIN vehicle_registration v ON v.id = a.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(a.status) = 'active';

**How many active authorization certificate** -> USE authorization_detail table:
SELECT COUNT(*) AS activecount FROM authorization_detail au JOIN vehicle_registration v ON v.id = au.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(au.status) = 'active';

**How many active permit certificate** -> USE permit table:
SELECT COUNT(*) AS activecount FROM permit p JOIN vehicle_registration v ON v.id = p.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(p.status) = 'active';

**How many active insurance certificate** -> USE insurance table:
SELECT COUNT(*) AS activecount FROM insurance i JOIN vehicle_registration v ON v.id = i.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(i.status) = 'active';

**How many active fitness certificate** -> USE fitness table:
SELECT COUNT(*) AS activecount FROM fitness f JOIN vehicle_registration v ON v.id = f.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(f.status) = 'active';

**How many active puc certificate** -> USE puc table:
SELECT COUNT(*) AS activecount FROM puc pu JOIN vehicle_registration v ON v.id = pu.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(pu.status) = 'active';

CRITICAL: ALWAYS JOIN WITH vehicle_registration FOR FILTERING
NEVER USE vehicle_registration ALONE FOR CERTIFICATE COUNTS
CERTIFICATE QUESTIONS NEED SPECIFIC DOCUMENT TABLES + vehicle_registration JOIN

## MANDATORY STEPS:
1. READ QUESTION: Look for document type keywords (mv tax, aitp, authorization, permit, insurance, fitness, puc)
2. MATCH TO TABLE: Use exact table mapping from examples above
3. USE PATTERN: Always use document_table + vehicle_registration JOIN
4. NEVER: Use vehicle_registration alone for certificate counts
5. VERIFY: Check table name matches document type before generating query

## QUERY GENERATION RULES:
- FLEXIBLE DETECTION: Look for ANY combination of active + counting keywords + document types
- USE exact ACTIVE COUNT pattern for all detected active count queries
- REPLACE [table_name] and [table_alias] based on CORRECT document type mapping
- SET :from_date and :to_date parameters for time periods (NULL if no period mentioned)
- SET :branch_ids parameter (use ALL branches if no specific branch mentioned)
- For calendar periods: Calculate exact ranges (Monday-Sunday, 1st-last day)
- INTELLIGENT date detection: 'this week', 'last month', 'year 2024', etc.
- BRANCH filter: Only apply if user specifies branch name";
        }

        private async Task<string> GenerateSQLQueryAsync(string question, string schema)
        {
            // Pre-process question to identify correct table
            var questionLower = question.ToLower();
            string targetTable = "";
            string tableAlias = "";
            
            if (questionLower.Contains("mv tax") || questionLower.Contains("mvtax"))
            {
                targetTable = "mvtax";
                tableAlias = "m";
            }
            else if (questionLower.Contains("aitp"))
            {
                targetTable = "aitp_detail";
                tableAlias = "a";
            }
            else if (questionLower.Contains("authorization"))
            {
                targetTable = "authorization_detail";
                tableAlias = "au";
            }
            else if (questionLower.Contains("insurance"))
            {
                targetTable = "insurance";
                tableAlias = "i";
            }
            else if (questionLower.Contains("fitness"))
            {
                targetTable = "fitness";
                tableAlias = "f";
            }
            else if (questionLower.Contains("puc"))
            {
                targetTable = "puc";
                tableAlias = "pu";
            }
            else if (questionLower.Contains("permit"))
            {
                targetTable = "permit";
                tableAlias = "p";
            }
            
            // If no table identified, return empty to trigger error response
            if (string.IsNullOrEmpty(targetTable))
            {
                return "";
            }
            
            var prompt = $@"
QUESTION: {question}
TARGET TABLE: {targetTable}
TABLE ALIAS: {tableAlias}

Generate SQL using this EXACT pattern:
SELECT COUNT(*) AS activecount 
FROM {targetTable} {tableAlias} 
JOIN vehicle_registration v ON v.id = {tableAlias}.vehicle_id 
WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') 
  AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') 
  AND LOWER({tableAlias}.status) = 'active';

Return ONLY the SQL query.

DATABASE SCHEMA:
{schema}";

            var chatCompletionsOptions = new ChatCompletionsOptions()
            {
                DeploymentName = _deploymentName,
                Messages =
                {
                    new ChatRequestSystemMessage($"You are a PostgreSQL expert. Use the specified table '{targetTable}' with alias '{tableAlias}'. Return ONLY the SQL query."),
                    new ChatRequestUserMessage(prompt)
                },
                MaxTokens = 200,
                Temperature = 0.1f
            };

            var response = await _openAIClient.GetChatCompletionsAsync(chatCompletionsOptions);
            var sqlQuery = response.Value.Choices[0].Message.Content.Trim();
            
            // Clean up any JSON formatting if present
            if (sqlQuery.StartsWith("{"))
            {
                try
                {
                    var jsonDoc = JsonDocument.Parse(sqlQuery);
                    if (jsonDoc.RootElement.TryGetProperty("sql", out var sqlElement))
                    {
                        sqlQuery = sqlElement.GetString() ?? sqlQuery;
                    }
                }
                catch
                {
                    // If JSON parsing fails, use original response
                }
            }
            
            return sqlQuery;
        }

        private async Task<string> ExecuteQueryAsync(string sqlQuery)
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                using var command = new NpgsqlCommand(sqlQuery, connection);
                using var reader = await command.ExecuteReaderAsync();
                
                var results = new List<Dictionary<string, object>>();
                
                while (await reader.ReadAsync())
                {
                    var row = new Dictionary<string, object>();
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        row[reader.GetName(i)] = reader.GetValue(i);
                    }
                    results.Add(row);
                }
                
                return JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true });
            }
            catch (Exception ex)
            {
                return $"Query execution error: {ex.Message}";
            }
        }

        private async Task<string> FormatResponseWithExplanationAsync(string originalQuestion, string sqlQuery, string queryResult)
        {
            var prompt = $@"
USER ASKED: {originalQuestion}

SQL QUERY USED: {sqlQuery}

DATABASE RESULT: {queryResult}

Provide a response in this format:
1. Natural language answer to the user's question
2. Brief explanation of what the query does
3. Add this at the end: '\n\n📊 **SQL Query Used:**\n```sql\n{sqlQuery}\n```\n\n💡 **Explanation:** [Brief explanation of what this query does and which tables it accesses]'

Guidelines:
- Use clear, conversational language
- Include specific numbers and details
- Format currency with ₹ symbol
- If no results, mention no records found
- Keep explanations simple

Response:";

            var chatCompletionsOptions = new ChatCompletionsOptions()
            {
                DeploymentName = _deploymentName,
                Messages =
                {
                    new ChatRequestSystemMessage("You are a helpful assistant that explains database results and SQL queries in plain English."),
                    new ChatRequestUserMessage(prompt)
                },
                MaxTokens = 500,
                Temperature = 0.3f
            };

            var response = await _openAIClient.GetChatCompletionsAsync(chatCompletionsOptions);
            return response.Value.Choices[0].Message.Content.Trim();
        }













        private async Task<List<Dictionary<string, object>>> GetTableDataAsync(string query)
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                using var command = new NpgsqlCommand(query, connection);
                using var reader = await command.ExecuteReaderAsync();
                
                var results = new List<Dictionary<string, object>>();
                
                while (await reader.ReadAsync())
                {
                    var row = new Dictionary<string, object>();
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        row[reader.GetName(i)] = reader.GetValue(i)?.ToString() ?? "";
                    }
                    results.Add(row);
                }
                
                return results;
            }
            catch
            {
                return new List<Dictionary<string, object>>();
            }
        }


    }
}