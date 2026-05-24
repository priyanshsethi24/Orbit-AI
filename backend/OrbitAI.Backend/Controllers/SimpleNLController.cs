using Microsoft.AspNetCore.Mvc;
using OrbitAI.Backend.Services;

namespace OrbitAI.Backend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SimpleNLController : ControllerBase
    {
        private readonly NLtoSQLService _nlToSql;
        private readonly SQLExecutorService _sqlExecutor;
        private readonly ResultToNLService _resultToNL;

        public SimpleNLController(
            NLtoSQLService nlToSql,
            SQLExecutorService sqlExecutor,
            ResultToNLService resultToNL)
        {
            _nlToSql = nlToSql;
            _sqlExecutor = sqlExecutor;
            _resultToNL = resultToNL;
        }

        [HttpPost("query")]
        public async Task<IActionResult> ProcessQuery([FromBody] SimpleQueryRequest request)
        {
            try
            {
                // Step 1: NL → SQL
                var sql = await _nlToSql.GenerateSQL(request.Question);
                
                // Step 2: Execute SQL
                var results = await _sqlExecutor.Execute(sql);
                
                // Step 3: SQL Results → Natural Language
                var answer = await _resultToNL.ConvertToNaturalLanguage(results, request.Question);

                return Ok(new {
                    question = request.Question,
                    answer = answer,
                    sql = sql,
                    count = results.Count,
                    data = results.Take(10)
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }
    }

    public class SimpleQueryRequest
    {
        public string Question { get; set; } = "";
    }
}