using Npgsql;
using Dapper;

namespace OrbitAI.Backend.Services
{
    public class SQLExecutorService
    {
        private readonly string _connectionString;
        private static readonly SemaphoreSlim _semaphore = new(10, 10);

        public SQLExecutorService(IConfiguration config)
        {
            var connString = config.GetConnectionString("DefaultConnection");
            var builder = new NpgsqlConnectionStringBuilder(connString)
            {
                MaxPoolSize = 10,
                MinPoolSize = 2,
                ConnectionLifetime = 60,
                ConnectionIdleLifetime = 30,
                Timeout = 30
            };
            _connectionString = builder.ToString();
        }

        public async Task<List<Dictionary<string, object>>> Execute(string sql)
        {
            if (!sql.Trim().ToUpper().StartsWith("SELECT"))
                throw new Exception("Only SELECT queries allowed");

            await _semaphore.WaitAsync();
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                using var command = new NpgsqlCommand(sql, connection);
                command.CommandTimeout = 30;
                
                var results = await connection.QueryAsync(sql);
                return results.Select(row => (Dictionary<string, object>)row).ToList();
            }
            finally
            {
                _semaphore.Release();
            }
        }
    }
}