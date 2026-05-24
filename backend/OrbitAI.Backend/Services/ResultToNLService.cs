using Azure.AI.OpenAI;
using Azure;
using System.Text.Json;

namespace OrbitAI.Backend.Services
{
    public class ResultToNLService
    {
        private readonly OpenAIClient _client;
        private readonly string _deploymentName;

        public ResultToNLService(IConfiguration config)
        {
            var endpoint = config["AzureOpenAI:Endpoint"];
            var apiKey = config["AzureOpenAI:ApiKey"];
            _deploymentName = config["AzureOpenAI:DeploymentName"];
            _client = new OpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
        }

        public async Task<string> ConvertToNaturalLanguage(List<Dictionary<string, object>> results, string userQuestion)
        {
            if (results.Count == 0)
            {
                return GenerateNoResultsResponse(userQuestion);
            }

            var insights = AnalyzeResultInsights(results, userQuestion);
            var summary = PrepareResultSummary(results, 3);

            var prompt = $@"You are an expert ERP data analyst. Convert these database results into a professional, insightful business summary.

User Question: {userQuestion}
Total Records: {results.Count}
Key Insights: {insights}
Sample Data: {summary}

Provide a comprehensive business summary that:
1. Directly answers the user's question with specific numbers
2. Highlights critical business insights (expired items, high values, patterns)
3. Uses professional ERP terminology
4. Mentions actionable items if any
5. Keeps response focused and informative (3-5 sentences)

Business Summary:";

            var options = new ChatCompletionsOptions()
            {
                DeploymentName = _deploymentName,
                Messages = {
                    new ChatRequestSystemMessage("You are a professional ERP business analyst who converts data into actionable business insights."),
                    new ChatRequestUserMessage(prompt)
                },
                MaxTokens = 400,
                Temperature = 0.2f
            };

            try
            {
                var response = await _client.GetChatCompletionsAsync(options);
                return CleanResponse(response.Value.Choices[0].Message.Content.Trim());
            }
            catch
            {
                return GenerateFallbackResponse(results, userQuestion);
            }
        }
        
        private string GenerateNoResultsResponse(string question)
        {
            var lowerQuestion = question.ToLower();
            
            if (lowerQuestion.Contains("expired"))
                return "Excellent news! No expired documents found. Your compliance status is current and no immediate action is required.";
            if (lowerQuestion.Contains("missing") || lowerQuestion.Contains("pending"))
                return "Great! No missing or pending items found. Your documentation appears to be complete and up-to-date.";
            if (lowerQuestion.Contains("renewal"))
                return "No renewal requirements found at this time. Your fleet documentation is current and compliant.";
                
            return "No records match your search criteria. This may indicate good compliance status or suggest refining your search parameters.";
        }
        
        private string AnalyzeResultInsights(List<Dictionary<string, object>> results, string question)
        {
            var insights = new List<string>();
            
            // Date analysis for compliance tracking
            var dateFields = results.FirstOrDefault()?.Keys.Where(k => 
                k.ToLower().Contains("date") || k.ToLower().Contains("end_date")
            ).ToList() ?? new List<string>();
            
            foreach (var dateField in dateFields)
            {
                var validDates = results.Where(r => r.ContainsKey(dateField) && r[dateField] != null)
                                       .Select(r => DateTime.TryParse(r[dateField].ToString(), out var d) ? d : (DateTime?)null)
                                       .Where(d => d.HasValue)
                                       .Select(d => d.Value)
                                       .ToList();
                                       
                if (validDates.Any())
                {
                    var expired = validDates.Count(d => d < DateTime.Now);
                    var expiringSoon = validDates.Count(d => d >= DateTime.Now && d <= DateTime.Now.AddDays(30));
                    var expiringSoon90 = validDates.Count(d => d >= DateTime.Now && d <= DateTime.Now.AddDays(90));
                    
                    if (expired > 0) insights.Add($"{expired} already expired");
                    if (expiringSoon > 0) insights.Add($"{expiringSoon} expiring within 30 days");
                    else if (expiringSoon90 > 0) insights.Add($"{expiringSoon90} expiring within 90 days");
                }
            }
            
            // Financial analysis
            var amountFields = results.FirstOrDefault()?.Keys.Where(k => 
                k.ToLower().Contains("amount") || k.ToLower().Contains("premium") || k.ToLower().Contains("value")
            ).ToList() ?? new List<string>();
            
            foreach (var amountField in amountFields)
            {
                var amounts = results.Where(r => r.ContainsKey(amountField) && r[amountField] != null)
                                   .Select(r => decimal.TryParse(r[amountField].ToString(), out var a) ? a : (decimal?)null)
                                   .Where(a => a.HasValue && a.Value > 0)
                                   .Select(a => a.Value)
                                   .ToList();
                                   
                if (amounts.Any())
                {
                    var total = amounts.Sum();
                    var average = amounts.Average();
                    var highValue = amounts.Count(a => a > average * 2);
                    
                    insights.Add($"Total value: ₹{total:N0}");
                    if (highValue > 0) insights.Add($"{highValue} high-value items");
                }
            }
            
            // Status distribution analysis
            var statusFields = results.FirstOrDefault()?.Keys.Where(k => 
                k.ToLower().Contains("status") || k.ToLower().Contains("type")
            ).ToList() ?? new List<string>();
            
            foreach (var statusField in statusFields)
            {
                var statusGroups = results.Where(r => r.ContainsKey(statusField) && r[statusField] != null)
                                         .GroupBy(r => r[statusField].ToString())
                                         .ToDictionary(g => g.Key, g => g.Count());
                                         
                if (statusGroups.Count > 1)
                {
                    var dominant = statusGroups.OrderByDescending(kvp => kvp.Value).First();
                    insights.Add($"Majority {statusField}: {dominant.Key} ({dominant.Value} items)");
                }
            }
            
            return insights.Any() ? string.Join("; ", insights) : "Standard distribution";
        }
        
        private string PrepareResultSummary(List<Dictionary<string, object>> results, int maxRows)
        {
            var sample = results.Take(maxRows).Select(row => 
            {
                var cleanRow = new Dictionary<string, object>();
                foreach (var kvp in row.Take(6)) // Show more relevant columns
                {
                    var value = kvp.Value?.ToString() ?? "null";
                    // Truncate long values
                    if (value.Length > 50) value = value.Substring(0, 47) + "...";
                    cleanRow[kvp.Key] = value;
                }
                return cleanRow;
            }).ToList();
            
            return JsonSerializer.Serialize(sample, new JsonSerializerOptions { WriteIndented = false });
        }
        
        private string CleanResponse(string response)
        {
            return response.Replace("Business Summary:", "")
                          .Replace("Summary:", "")
                          .Replace("Response:", "")
                          .Trim();
        }
        
        private string GenerateFallbackResponse(List<Dictionary<string, object>> results, string question)
        {
            var count = results.Count;
            var lowerQuestion = question.ToLower();
            
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                return $"Analysis complete: {count} vehicles have expired insurance policies. Immediate renewal action required to maintain fleet compliance and avoid penalties.";
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("fitness"))
                return $"Compliance alert: {count} vehicles have expired fitness certificates. These vehicles cannot legally operate until certificates are renewed.";
            if (lowerQuestion.Contains("active") && lowerQuestion.Contains("vehicle"))
                return $"Fleet status: {count} vehicles are currently active and operational in your system, representing your available fleet capacity.";
            if (lowerQuestion.Contains("renewal"))
                return $"Renewal tracking: {count} items require renewal attention. Proactive management of these renewals will ensure continued compliance.";
                
            return $"Data retrieved successfully: {count} records found matching your criteria. The results provide comprehensive information for your vehicle management analysis.";
        }
    }
}