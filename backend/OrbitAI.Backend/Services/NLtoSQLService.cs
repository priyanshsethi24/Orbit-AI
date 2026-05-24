using Azure.AI.OpenAI;
using Azure;
using System.Text.Json;

namespace OrbitAI.Backend.Services
{
    public class NLtoSQLService
    {
        private readonly OpenAIClient _client;
        private readonly string _deploymentName;
        private readonly string _schema;

        public NLtoSQLService(IConfiguration config)
        {
            var endpoint = config["AzureOpenAI:Endpoint"];
            var apiKey = config["AzureOpenAI:ApiKey"];
            _deploymentName = config["AzureOpenAI:DeploymentName"];
            _client = new OpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
            _schema = GetSchemaDescription();
        }

        public async Task<string> GenerateSQL(string userQuestion)
        {
            var prompt = $@"
Schema: {_schema}
User question: ""{userQuestion}""
Write a safe SELECT query only.";

            var options = new ChatCompletionsOptions()
            {
                DeploymentName = _deploymentName,
                Messages = {
                    new ChatRequestSystemMessage("You are an expert SQL generator. Return only valid PostgreSQL SELECT queries."),
                    new ChatRequestUserMessage(prompt)
                },
                MaxTokens = 300,
                Temperature = 0.1f
            };

            var response = await _client.GetChatCompletionsAsync(options);
            return response.Value.Choices[0].Message.Content.Trim();
        }

        private string GetSchemaDescription()
        {
            return @"You are Orbit AI for Chartered ERP Vehicle Management System.

## DATABASE SCHEMA:
vehicle_registration: id (UUID, PK), registration_number, vehicle_type, rto_status, current_status, status
permit: id (UUID, PK), vehicle_id (UUID), permit_no, permit_type, start_date, end_date, status, receipt_amount
fitness: id (UUID, PK), vehicle_id (UUID), fitness_no, start_date, end_date, status, receipt_amount
insurance: id (UUID, PK), vehicle_id (UUID), policy_no, start_date, end_date, gross_premium_amount, status
puc: id (UUID, PK), vehicle_id (UUID), puc_no, start_date, end_date, status, receipt_amount
mvtax: id (UUID, PK), vehicle_id (UUID), mvtax_no, start_date, end_date, status, receipt_amount
aitp_detail: id (UUID, PK), vehicle_id (UUID), aitp_no, start_date, end_date, status
authorization_detail: id (UUID, PK), vehicle_id (UUID), authorization_no, start_date, end_date, status

## MANDATORY PATTERNS:
### EXPIRING DOCUMENTS:
SELECT COUNT(*) AS activecount FROM [table] t JOIN vehicle_registration v ON v.id = t.vehicle_id WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(t.status) = 'active' AND t.end_date BETWEEN CURRENT_DATE AND CURRENT_DATE + INTERVAL '[X] days';

### RENEWAL/EXPIRED:
SELECT COUNT(*) AS total_count FROM (SELECT DISTINCT ON (v.id) t.id FROM vehicle_registration v JOIN [table] t ON t.vehicle_id = v.id WHERE LOWER(v.status) = 'active' AND v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5', 'a51d970e-05b3-4a69-9bfb-31d55914ebf2') AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774', 'af105f46-b61b-11ef-9cd2-0242ac120002') AND LOWER(t.status) = 'inactive' ORDER BY v.id, t.end_date DESC) t;

RULES: Always use proper vehicle status filtering. For 'expiring in X days' use EXPIRING pattern. For 'renewal' use RENEWAL pattern.";
        }
    }
}