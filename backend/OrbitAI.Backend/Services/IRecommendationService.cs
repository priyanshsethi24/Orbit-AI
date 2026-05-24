namespace OrbitAI.Backend.Services
{
    public interface IRecommendationService
    {
        Task<List<string>> GetRecommendationsAsync(string question);
    }
}