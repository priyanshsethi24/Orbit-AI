using System.Security.Claims;

namespace OrbitAI.Backend.Services
{
    public interface IRBACService
    {
        Task<bool> HasPermissionAsync(ClaimsPrincipal user, string resource, string action);
        Task<string> GetUserTenantIdAsync(ClaimsPrincipal user);
        Task<List<string>> GetUserBranchesAsync(ClaimsPrincipal user);
        string ApplyDataFilters(string sqlQuery, ClaimsPrincipal user);
    }

    public class RBACService : IRBACService
    {
        private readonly ILogger<RBACService> _logger;
        private readonly Dictionary<string, List<string>> _rolePermissions;

        public RBACService(ILogger<RBACService> logger)
        {
            _logger = logger;
            
            // Define role-based permissions
            _rolePermissions = new Dictionary<string, List<string>>
            {
                ["Admin"] = new List<string> { "read:all", "write:all", "export:all", "analytics:all" },
                ["Manager"] = new List<string> { "read:branch", "write:branch", "export:branch", "analytics:branch" },
                ["User"] = new List<string> { "read:own", "export:own" },
                ["Viewer"] = new List<string> { "read:limited" }
            };
        }

        public Task<bool> HasPermissionAsync(ClaimsPrincipal user, string resource, string action)
        {
            if (user?.Identity?.IsAuthenticated != true)
                return Task.FromResult(false);

            var userRole = user.FindFirst(ClaimTypes.Role)?.Value;
            if (string.IsNullOrEmpty(userRole))
                return Task.FromResult(false);

            var permission = $"{action}:{resource}";
            
            if (_rolePermissions.TryGetValue(userRole, out var permissions))
            {
                var result = permissions.Contains(permission) || permissions.Contains($"{action}:all");
                return Task.FromResult(result);
            }

            return Task.FromResult(false);
        }

        public Task<string> GetUserTenantIdAsync(ClaimsPrincipal user)
        {
            var result = user.FindFirst("TenantId")?.Value ?? "00000000-0000-0000-0000-000000000000";
            return Task.FromResult(result);
        }

        public Task<List<string>> GetUserBranchesAsync(ClaimsPrincipal user)
        {
            var branchClaim = user.FindFirst("BranchIds")?.Value;
            if (string.IsNullOrEmpty(branchClaim))
                return Task.FromResult(new List<string>());

            var result = branchClaim.Split(',').ToList();
            return Task.FromResult(result);
        }

        public string ApplyDataFilters(string sqlQuery, ClaimsPrincipal user)
        {
            var userRole = user.FindFirst(ClaimTypes.Role)?.Value;
            var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var tenantId = user.FindFirst("TenantId")?.Value ?? "00000000-0000-0000-0000-000000000000";

            // Apply tenant isolation
            if (!sqlQuery.Contains("tenant_id", StringComparison.OrdinalIgnoreCase))
            {
                sqlQuery = AddTenantFilter(sqlQuery, tenantId);
            }

            // Apply role-based filters
            switch (userRole?.ToLower())
            {
                case "admin":
                    // Admin sees all data within tenant
                    break;
                    
                case "manager":
                    // Manager sees branch-level data
                    var branches = GetUserBranchesAsync(user).Result;
                    if (branches.Any())
                    {
                        var branchFilter = $"branch IN ('{string.Join("','", branches)}')";
                        sqlQuery = AddWhereClause(sqlQuery, branchFilter);
                    }
                    break;
                    
                case "user":
                    // User sees only their own data
                    sqlQuery = AddWhereClause(sqlQuery, $"created_by = '{userId}'");
                    break;
                    
                default:
                    // Viewer or unknown role - very limited access
                    sqlQuery = AddWhereClause(sqlQuery, "1=0"); // No data
                    break;
            }

            return sqlQuery;
        }

        private string AddTenantFilter(string sqlQuery, string tenantId)
        {
            return AddWhereClause(sqlQuery, $"tenant_id = '{tenantId}'");
        }

        private string AddWhereClause(string sqlQuery, string condition)
        {
            var whereIndex = sqlQuery.IndexOf("WHERE", StringComparison.OrdinalIgnoreCase);
            
            if (whereIndex > 0)
            {
                // WHERE clause exists, add AND condition
                var insertIndex = whereIndex + 5; // After "WHERE"
                return sqlQuery.Insert(insertIndex, $" ({condition}) AND");
            }
            else
            {
                // No WHERE clause, add one
                var fromIndex = sqlQuery.LastIndexOf("FROM", StringComparison.OrdinalIgnoreCase);
                if (fromIndex > 0)
                {
                    var nextClauseIndex = FindNextClause(sqlQuery, fromIndex);
                    var insertIndex = nextClauseIndex > 0 ? nextClauseIndex : sqlQuery.Length;
                    return sqlQuery.Insert(insertIndex, $" WHERE {condition}");
                }
            }

            return sqlQuery;
        }

        private int FindNextClause(string sqlQuery, int startIndex)
        {
            var clauses = new[] { "GROUP BY", "ORDER BY", "HAVING", "LIMIT", "OFFSET" };
            var minIndex = int.MaxValue;

            foreach (var clause in clauses)
            {
                var index = sqlQuery.IndexOf(clause, startIndex, StringComparison.OrdinalIgnoreCase);
                if (index > 0 && index < minIndex)
                {
                    minIndex = index;
                }
            }

            return minIndex == int.MaxValue ? -1 : minIndex;
        }
    }
}