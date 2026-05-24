using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace OrbitAI.Backend.Services
{
    public interface ICachingService
    {
        Task<T?> GetAsync<T>(string key) where T : class;
        Task SetAsync<T>(string key, T value, TimeSpan? expiration = null) where T : class;
        Task RemoveAsync(string key);
        Task RemoveByPatternAsync(string pattern);
        string GenerateQueryCacheKey(string sqlQuery, string userId, string tenantId);
    }

    public class CachingService : ICachingService
    {
        private readonly IMemoryCache _memoryCache;
        private readonly IDistributedCache _distributedCache;
        private readonly ILogger<CachingService> _logger;
        private readonly bool _useDistributedCache;

        public CachingService(
            IMemoryCache memoryCache,
            IDistributedCache distributedCache,
            ILogger<CachingService> logger,
            IConfiguration configuration)
        {
            _memoryCache = memoryCache;
            _distributedCache = distributedCache;
            _logger = logger;
            _useDistributedCache = configuration.GetValue<bool>("Caching:UseDistributed", false);
        }

        public async Task<T?> GetAsync<T>(string key) where T : class
        {
            try
            {
                if (_useDistributedCache)
                {
                    var distributedValue = await _distributedCache.GetStringAsync(key);
                    if (!string.IsNullOrEmpty(distributedValue))
                    {
                        return JsonSerializer.Deserialize<T>(distributedValue);
                    }
                }
                else
                {
                    if (_memoryCache.TryGetValue(key, out T? cachedValue))
                    {
                        return cachedValue;
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error retrieving cached value for key: {Key}", key);
                return null;
            }
        }

        public async Task SetAsync<T>(string key, T value, TimeSpan? expiration = null) where T : class
        {
            try
            {
                var defaultExpiration = TimeSpan.FromMinutes(15);
                var cacheExpiration = expiration ?? defaultExpiration;

                if (_useDistributedCache)
                {
                    var serializedValue = JsonSerializer.Serialize(value);
                    var options = new DistributedCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = cacheExpiration
                    };
                    await _distributedCache.SetStringAsync(key, serializedValue, options);
                }
                else
                {
                    var options = new MemoryCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = cacheExpiration,
                        SlidingExpiration = TimeSpan.FromMinutes(5),
                        Priority = CacheItemPriority.Normal
                    };
                    _memoryCache.Set(key, value, options);
                }

                _logger.LogDebug("Cached value for key: {Key} with expiration: {Expiration}", key, cacheExpiration);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error caching value for key: {Key}", key);
            }
        }

        public async Task RemoveAsync(string key)
        {
            try
            {
                if (_useDistributedCache)
                {
                    await _distributedCache.RemoveAsync(key);
                }
                else
                {
                    _memoryCache.Remove(key);
                }

                _logger.LogDebug("Removed cached value for key: {Key}", key);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error removing cached value for key: {Key}", key);
            }
        }

        public Task RemoveByPatternAsync(string pattern)
        {
            // This is a simplified implementation
            // In production, you might want to use Redis with pattern matching
            _logger.LogInformation("Pattern-based cache removal requested for pattern: {Pattern}", pattern);
            
            // For memory cache, we'd need to track keys separately
            // For distributed cache like Redis, use SCAN with pattern matching
            return Task.CompletedTask;
        }

        public string GenerateQueryCacheKey(string sqlQuery, string userId, string tenantId)
        {
            var keyData = $"{sqlQuery}|{userId}|{tenantId}";
            using var sha256 = SHA256.Create();
            var hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(keyData));
            var hash = Convert.ToBase64String(hashBytes);
            return $"query:{hash}";
        }
    }

    public class QueryOptimizationService
    {
        private readonly ICachingService _cachingService;
        private readonly ILogger<QueryOptimizationService> _logger;
        private readonly Dictionary<string, string> _queryOptimizations;

        public QueryOptimizationService(ICachingService cachingService, ILogger<QueryOptimizationService> logger)
        {
            _cachingService = cachingService;
            _logger = logger;
            
            // Common query optimizations
            _queryOptimizations = new Dictionary<string, string>
            {
                // Add indexes hints for common patterns
                ["COUNT(*) FROM vehicle_registration"] = "Use index on (tenant_id, status)",
                ["JOIN insurance"] = "Use index on (vehicle_id, status, end_date)",
                ["WHERE end_date <"] = "Use index on (end_date, status)",
                ["ORDER BY created_at"] = "Use index on (created_at DESC)"
            };
        }

        public async Task<List<Dictionary<string, object>>> ExecuteOptimizedQuery(
            string sqlQuery, 
            string userId, 
            string tenantId,
            Func<string, Task<List<Dictionary<string, object>>>> queryExecutor)
        {
            // Generate cache key
            var cacheKey = _cachingService.GenerateQueryCacheKey(sqlQuery, userId, tenantId);
            
            // Try to get from cache first
            var cachedResult = await _cachingService.GetAsync<List<Dictionary<string, object>>>(cacheKey);
            if (cachedResult != null)
            {
                _logger.LogDebug("Query result retrieved from cache");
                return cachedResult;
            }

            // Optimize query before execution
            var optimizedQuery = OptimizeQuery(sqlQuery);
            
            // Execute query
            var startTime = DateTime.UtcNow;
            var result = await queryExecutor(optimizedQuery);
            var executionTime = DateTime.UtcNow - startTime;
            
            _logger.LogInformation("Query executed in {ExecutionTime}ms", executionTime.TotalMilliseconds);

            // Cache result based on query type and size
            var cacheExpiration = DetermineCacheExpiration(sqlQuery, result.Count);
            await _cachingService.SetAsync(cacheKey, result, cacheExpiration);

            return result;
        }

        private string OptimizeQuery(string sqlQuery)
        {
            var optimized = sqlQuery;

            // Add query hints based on patterns
            foreach (var optimization in _queryOptimizations)
            {
                if (sqlQuery.Contains(optimization.Key, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogDebug("Query optimization suggestion: {Suggestion}", optimization.Value);
                }
            }

            // Ensure proper indexing hints
            if (optimized.Contains("COUNT(*)", StringComparison.OrdinalIgnoreCase))
            {
                // For count queries, we might want to use approximate counts for large datasets
                optimized = optimized.Replace("COUNT(*)", "COUNT(1)");
            }

            return optimized;
        }

        private TimeSpan DetermineCacheExpiration(string sqlQuery, int resultCount)
        {
            // Cache strategy based on query characteristics
            if (sqlQuery.Contains("COUNT", StringComparison.OrdinalIgnoreCase))
            {
                return TimeSpan.FromMinutes(30); // Count queries can be cached longer
            }
            
            if (sqlQuery.Contains("expired", StringComparison.OrdinalIgnoreCase) || 
                sqlQuery.Contains("expiring", StringComparison.OrdinalIgnoreCase))
            {
                return TimeSpan.FromMinutes(5); // Expiry data changes frequently
            }
            
            if (resultCount > 1000)
            {
                return TimeSpan.FromHours(1); // Large result sets cached longer
            }
            
            return TimeSpan.FromMinutes(15); // Default cache time
        }
    }
}