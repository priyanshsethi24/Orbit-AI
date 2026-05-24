namespace OrbitAI.Backend.Models
{
    public class Location
    {
        public string? DisplayName { get; set; }
        public double Lat { get; set; }
        public double Lon { get; set; }
        public Address? Address { get; set; }
    }

    public class Address
    {
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Country { get; set; }
    }
}
