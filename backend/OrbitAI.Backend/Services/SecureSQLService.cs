using System.Text.RegularExpressions;
using System.Text.Json;
using System.Security;

namespace OrbitAI.Backend.Services
{
    public interface ISecureSQLService
    {
        Task<string> ValidateAndSanitizeSQL(string sqlQuery);
        bool IsQuerySafe(string sqlQuery);
        string SanitizeUserInput(string input);
    }

    public class SecureSQLService : ISecureSQLService
    {
        private readonly ILogger<SecureSQLService> _logger;
        private readonly HashSet<string> _allowedTables;
        private readonly HashSet<string> _blockedKeywords;

        public SecureSQLService(ILogger<SecureSQLService> logger)
        {
            _logger = logger;
            
            // Whitelist of allowed tables
            _allowedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "vehicle_registration", "insurance", "fitness", "permit", "puc", 
                "mvtax", "aitp_detail", "authorization_detail", "static_general_master", 
                "static_master_group"
            };

            // Blacklist of dangerous SQL keywords
            _blockedKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "DROP", "DELETE", "UPDATE", "INSERT", "ALTER", "CREATE", "TRUNCATE",
                "EXEC", "EXECUTE", "MERGE", "GRANT", "REVOKE", "BULK", "OPENROWSET",
                "OPENDATASOURCE", "xp_", "sp_", "SHUTDOWN", "BACKUP", "RESTORE"
            };
        }

        public Task<string> ValidateAndSanitizeSQL(string sqlQuery)
        {
            if (string.IsNullOrWhiteSpace(sqlQuery))
                throw new ArgumentException("SQL query cannot be empty");

            // Remove comments and normalize whitespace
            var sanitized = RemoveComments(sqlQuery);
            sanitized = NormalizeWhitespace(sanitized);

            // Validate query safety
            if (!IsQuerySafe(sanitized))
                throw new SecurityException("Query contains unsafe operations");

            // Validate table access
            ValidateTableAccess(sanitized);

            // Add tenant isolation
            sanitized = AddTenantIsolation(sanitized);

            _logger.LogInformation("SQL query validated and sanitized successfully");
            return Task.FromResult(sanitized);
        }

        public bool IsQuerySafe(string sqlQuery)
        {
            var upperQuery = sqlQuery.ToUpper();

            // Must start with SELECT
            if (!upperQuery.TrimStart().StartsWith("SELECT"))
                return false;

            // Check for blocked keywords
            foreach (var keyword in _blockedKeywords)
            {
                if (Regex.IsMatch(upperQuery, $@"\b{keyword}\b", RegexOptions.IgnoreCase))
                    return false;
            }

            // Check for SQL injection patterns
            var injectionPatterns = new[]
            {
                @";\s*(DROP|DELETE|UPDATE|INSERT)",
                @"UNION\s+SELECT.*--",
                @"'.*OR.*'.*=.*'",
                @"--.*$",
                @"/\*.*\*/",
                @"xp_cmdshell",
                @"sp_executesql"
            };

            foreach (var pattern in injectionPatterns)
            {
                if (Regex.IsMatch(upperQuery, pattern, RegexOptions.IgnoreCase | RegexOptions.Multiline))
                    return false;
            }

            return true;
        }

        public string SanitizeUserInput(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            // Remove potentially dangerous characters
            input = Regex.Replace(input, @"[';--]", "");
            input = Regex.Replace(input, @"/\*.*?\*/", "", RegexOptions.Singleline);
            
            return input.Trim();
        }

        private void ValidateTableAccess(string sqlQuery)
        {
            var tablePattern = @"FROM\s+(\w+)|JOIN\s+(\w+)";
            var matches = Regex.Matches(sqlQuery, tablePattern, RegexOptions.IgnoreCase);

            foreach (Match match in matches)
            {
                var tableName = string.IsNullOrEmpty(match.Groups[1].Value) ? match.Groups[2].Value : match.Groups[1].Value;
                if (!_allowedTables.Contains(tableName))
                {
                    throw new UnauthorizedAccessException($"Access to table '{tableName}' is not allowed");
                }
            }
        }

        private string RemoveComments(string sql)
        {
            // Remove single-line comments
            sql = Regex.Replace(sql, @"--.*$", "", RegexOptions.Multiline);
            // Remove multi-line comments
            sql = Regex.Replace(sql, @"/\*.*?\*/", "", RegexOptions.Singleline);
            return sql;
        }

        private string NormalizeWhitespace(string sql)
        {
            return Regex.Replace(sql, @"\s+", " ").Trim();
        }

        private string AddTenantIsolation(string sqlQuery)
        {
            // Add tenant_id filter if not present
            if (!sqlQuery.Contains("tenant_id", StringComparison.OrdinalIgnoreCase))
            {
                var whereIndex = sqlQuery.IndexOf("WHERE", StringComparison.OrdinalIgnoreCase);
                if (whereIndex > 0)
                {
                    sqlQuery = sqlQuery.Insert(whereIndex + 5, " tenant_id = '00000000-0000-0000-0000-000000000000' AND");
                }
                else
                {
                    var fromIndex = sqlQuery.LastIndexOf("FROM", StringComparison.OrdinalIgnoreCase);
                    if (fromIndex > 0)
                    {
                        var tableEnd = sqlQuery.IndexOf(' ', fromIndex + 5);
                        if (tableEnd > 0)
                        {
                            sqlQuery = sqlQuery.Insert(tableEnd, " WHERE tenant_id = '00000000-0000-0000-0000-000000000000'");
                        }
                    }
                }
            }
            return sqlQuery;
        }
    }
}