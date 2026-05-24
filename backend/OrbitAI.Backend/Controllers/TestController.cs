using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace OrbitAI.Backend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TestController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public TestController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("connection")]
        public async Task<IActionResult> TestConnection()
        {
            try
            {
                var connectionString = _configuration.GetConnectionString("DefaultConnection");
                using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                
                return Ok(new { status = "Connected successfully", database = connection.Database });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("tables")]
        public async Task<IActionResult> GetTables()
        {
            try
            {
                var connectionString = _configuration.GetConnectionString("DefaultConnection");
                using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                
                var query = "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' ORDER BY table_name";
                using var command = new NpgsqlCommand(query, connection);
                using var reader = await command.ExecuteReaderAsync();
                
                var tables = new List<string>();
                while (await reader.ReadAsync())
                {
                    tables.Add(reader.GetString(0));
                }
                
                return Ok(new { tables });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("data/{tableName}")]
        public async Task<IActionResult> GetSampleData(string tableName)
        {
            try
            {
                var connectionString = _configuration.GetConnectionString("DefaultConnection");
                using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                
                var query = $"SELECT * FROM {tableName} LIMIT 5";
                using var command = new NpgsqlCommand(query, connection);
                using var reader = await command.ExecuteReaderAsync();
                
                var results = new List<Dictionary<string, object>>();
                while (await reader.ReadAsync())
                {
                    var row = new Dictionary<string, object>();
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        row[reader.GetName(i)] = reader.GetValue(i)?.ToString() ?? "null";
                    }
                    results.Add(row);
                }
                
                return Ok(new { table = tableName, sampleData = results, count = results.Count });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("schema/{tableName}")]
        public async Task<IActionResult> GetTableSchema(string tableName)
        {
            try
            {
                var connectionString = _configuration.GetConnectionString("DefaultConnection");
                using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                
                var query = @"SELECT column_name, data_type, is_nullable 
                             FROM information_schema.columns 
                             WHERE table_name = @tableName AND table_schema = 'public' 
                             ORDER BY ordinal_position";
                using var command = new NpgsqlCommand(query, connection);
                command.Parameters.AddWithValue("@tableName", tableName);
                using var reader = await command.ExecuteReaderAsync();
                
                var columns = new List<object>();
                while (await reader.ReadAsync())
                {
                    columns.Add(new {
                        name = reader.GetString(0),
                        type = reader.GetString(1),
                        nullable = reader.GetString(2)
                    });
                }
                
                return Ok(new { table = tableName, columns });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }
    }
}