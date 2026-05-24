using CsvHelper;
using CsvHelper.Configuration;
using OrbitAI.Backend.Models;
using System.Globalization;

namespace OrbitAI.Backend.Services
{
    public class RTOService
    {
        private readonly List<RTOEntry> _entries;

        public RTOService(IWebHostEnvironment env)
        {
            var filePath = Path.Combine(env.WebRootPath, "data", "RTO.csv");
            using var reader = new StreamReader(filePath);
            using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                HasHeaderRecord = true,
            });

            _entries = csv.GetRecords<RTOEntry>().ToList();
        }

        public RTOEntry? GetPlaceFromCode(string regCode)
        {
            return _entries.FirstOrDefault(e =>
                e.RegNo.Equals(regCode, StringComparison.OrdinalIgnoreCase));
        }
    }
}
