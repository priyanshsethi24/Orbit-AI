using OrbitAI.Backend.Models;
using System.Net.Http;
using System.Text.Json;

namespace OrbitAI.Backend.Services
{
    public class LocationService
    {
        private readonly HttpClient _httpClient;

        public LocationService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<(double? latitude, double? longitude)> GetCityLocationAsync(string cityName)
        {
            if (string.IsNullOrWhiteSpace(cityName))
                return (null, null);

            string url = $"https://nominatim.openstreetmap.org/search?q={cityName}&format=json&addressdetails=1";

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("User-Agent", "OrbitAI/1.0");

            var response = await _httpClient.SendAsync(request);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var locations = JsonSerializer.Deserialize<List<Location>>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            var best = locations?.FirstOrDefault();
            return best != null ? (best.Lat, best.Lon) : (null, null);
        }
    }
}
