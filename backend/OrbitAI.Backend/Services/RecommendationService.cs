namespace OrbitAI.Backend.Services
{
    public class RecommendationService : IRecommendationService
    {
        public async Task<List<string>> GetRecommendationsAsync(string question)
        {
            var questionLower = question.ToLower();
            var suggestions = new List<string>();

            if (questionLower.Contains("vehicle") || questionLower.Contains("car"))
            {
                suggestions.AddRange(new[]
                {
                    "Show vehicles with expired fitness certificates",
                    "List vehicles by registration date",
                    "Count active vehicles by city",
                    "Show vehicles with insurance expiring soon"
                });
            }
            else if (questionLower.Contains("expired") || questionLower.Contains("expir"))
            {
                suggestions.AddRange(new[]
                {
                    "Show all expired documents",
                    "List documents expiring in next 30 days",
                    "Count expired certificates by type",
                    "Show renewal reminders needed"
                });
            }
            else if (questionLower.Contains("fitness") || questionLower.Contains("certificate"))
            {
                suggestions.AddRange(new[]
                {
                    "Show fitness certificates expiring this month",
                    "Count valid fitness certificates",
                    "List overdue fitness renewals",
                    "Show fitness certificate history"
                });
            }
            else if (questionLower.Contains("insurance") || questionLower.Contains("policy"))
            {
                suggestions.AddRange(new[]
                {
                    "Show insurance policies expiring soon",
                    "List active insurance policies",
                    "Count vehicles without insurance",
                    "Show insurance renewal dates"
                });
            }
            else
            {
                suggestions.AddRange(new[]
                {
                    "How many vehicles are registered?",
                    "Show vehicle registration reports",
                    "List expired certificates",
                    "Show user activity"
                });
            }

            return await Task.FromResult(suggestions.Take(4).ToList());
        }
    }
}