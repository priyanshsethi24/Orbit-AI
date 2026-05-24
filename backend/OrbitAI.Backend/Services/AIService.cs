using Npgsql;

namespace OrbitAI.Backend.Services
{
    public interface IAIService
    {
        Task<string> ProcessQuestionAsync(string question);
    }

    public class AIService : IAIService
    {
        private readonly string _connectionString;
        private readonly string _openAIKey;

        public AIService(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection") ?? "";
            _openAIKey = configuration["OpenAI:ApiKey"] ?? "";
        }

        public async Task<string> ProcessQuestionAsync(string question)
        {
            try
            {
                // Simple keyword matching for now
                var lowerQuestion = question.ToLower();

                if (lowerQuestion.Contains("vehicle") && (lowerQuestion.Contains("today") || lowerQuestion.Contains("registered")))
                {
                    return await GetVehicleCountToday();
                }
                else if (lowerQuestion.Contains("user") && lowerQuestion.Contains("count"))
                {
                    return await GetUserCount();
                }
                else if (lowerQuestion.Contains("revenue") || lowerQuestion.Contains("payment") || lowerQuestion.Contains("income"))
                {
                    return await GetRevenueInfo();
                }
                else if (lowerQuestion.Contains("puc") && lowerQuestion.Contains("expir"))
                {
                    return await GetExpiredPUC();
                }
                else if (lowerQuestion.Contains("insurance") && lowerQuestion.Contains("expir"))
                {
                    return await GetExpiredInsurance();
                }
                else if (lowerQuestion.Contains("fitness") && lowerQuestion.Contains("expir"))
                {
                    return await GetExpiredFitness();
                }
                else if (lowerQuestion.Contains("total") && lowerQuestion.Contains("vehicle"))
                {
                    return await GetTotalVehicles();
                }
                else
                {
                    return @"I can help you with:
• Vehicle counts: 'How many vehicles registered today?'
• User information: 'How many users do we have?'
• Revenue data: 'What's our revenue this month?'
• Expired documents: 'Show me expired PUC certificates'
• Insurance status: 'Show me expired insurance'
• Fitness certificates: 'Show me expired fitness certificates'";
                }
            }
            catch (Exception ex)
            {
                return $"Sorry, I encountered an error: {ex.Message}";
            }
        }

        private async Task<string> GetVehicleCountToday()
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                var query = "SELECT COUNT(*) FROM vehicle_registration WHERE DATE(created_at) = CURRENT_DATE";
                using var command = new NpgsqlCommand(query, connection);
                
                var count = await command.ExecuteScalarAsync();
                return $"Today, {count} vehicles have been registered in the system.";
            }
            catch (Exception ex)
            {
                return $"Unable to fetch vehicle data: {ex.Message}";
            }
        }

        private async Task<string> GetUserCount()
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                var query = "SELECT COUNT(*) FROM \"user\" WHERE status = 'Active'";
                using var command = new NpgsqlCommand(query, connection);
                
                var count = await command.ExecuteScalarAsync();
                return $"There are currently {count} active users in the system.";
            }
            catch (Exception ex)
            {
                return $"Unable to fetch user data: {ex.Message}";
            }
        }

        private async Task<string> GetRevenueInfo()
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                // Get revenue from insurance, fitness, puc, permit, mvtax tables
                var query = @"
                    SELECT 
                        (SELECT COALESCE(SUM(receipt_amount), 0) FROM insurance WHERE EXTRACT(MONTH FROM created_at) = EXTRACT(MONTH FROM CURRENT_DATE)) +
                        (SELECT COALESCE(SUM(receipt_amount), 0) FROM fitness WHERE EXTRACT(MONTH FROM created_at) = EXTRACT(MONTH FROM CURRENT_DATE)) +
                        (SELECT COALESCE(SUM(receipt_amount), 0) FROM puc WHERE EXTRACT(MONTH FROM created_at) = EXTRACT(MONTH FROM CURRENT_DATE)) +
                        (SELECT COALESCE(SUM(receipt_amount), 0) FROM permit WHERE EXTRACT(MONTH FROM created_at) = EXTRACT(MONTH FROM CURRENT_DATE)) +
                        (SELECT COALESCE(SUM(receipt_amount), 0) FROM mvtax WHERE EXTRACT(MONTH FROM created_at) = EXTRACT(MONTH FROM CURRENT_DATE))
                    AS total_revenue";
                using var command = new NpgsqlCommand(query, connection);
                
                var revenue = await command.ExecuteScalarAsync();
                return $"This month's total revenue is ₹{revenue:N2}";
            }
            catch (Exception ex)
            {
                return $"Unable to fetch revenue data: {ex.Message}";
            }
        }

        private async Task<string> GetExpiredPUC()
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                var query = "SELECT COUNT(*) FROM puc WHERE end_date < CURRENT_DATE AND status = 'Active'";
                using var command = new NpgsqlCommand(query, connection);
                
                var count = await command.ExecuteScalarAsync();
                return $"There are {count} vehicles with expired PUC certificates that need renewal.";
            }
            catch (Exception ex)
            {
                return $"Unable to fetch PUC data: {ex.Message}";
            }
        }

        private async Task<string> GetExpiredInsurance()
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                var query = "SELECT COUNT(*) FROM insurance WHERE end_date < CURRENT_DATE AND status = 'Active'";
                using var command = new NpgsqlCommand(query, connection);
                
                var count = await command.ExecuteScalarAsync();
                return $"There are {count} vehicles with expired insurance policies that need renewal.";
            }
            catch (Exception ex)
            {
                return $"Unable to fetch insurance data: {ex.Message}";
            }
        }

        private async Task<string> GetExpiredFitness()
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                var query = "SELECT COUNT(*) FROM fitness WHERE end_date < CURRENT_DATE AND status = 'Active'";
                using var command = new NpgsqlCommand(query, connection);
                
                var count = await command.ExecuteScalarAsync();
                return $"There are {count} vehicles with expired fitness certificates that need renewal.";
            }
            catch (Exception ex)
            {
                return $"Unable to fetch fitness data: {ex.Message}";
            }
        }

        private async Task<string> GetTotalVehicles()
        {
            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                var query = "SELECT COUNT(*) FROM vehicle_registration WHERE status = 'Active'";
                using var command = new NpgsqlCommand(query, connection);
                
                var count = await command.ExecuteScalarAsync();
                return $"There are {count} total active vehicles registered in the system.";
            }
            catch (Exception ex)
            {
                return $"Unable to fetch vehicle data: {ex.Message}";
            }
        }
    }
}