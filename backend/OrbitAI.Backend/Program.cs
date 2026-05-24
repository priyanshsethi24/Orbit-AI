using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Configure Kestrel to use port 5002 - override all other configurations
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenLocalhost(5001);
});

// Add services to the container
builder.Services.AddControllers();
builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();

// Configure connection pooling
NpgsqlConnection.GlobalTypeMapper.EnableDynamicJson();
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var connectionStringBuilder = new NpgsqlConnectionStringBuilder(connectionString)
{
    MaxPoolSize = 20,
    MinPoolSize = 5,
    ConnectionLifetime = 300,
    ConnectionIdleLifetime = 60
};
builder.Configuration["ConnectionStrings:DefaultConnection"] = connectionStringBuilder.ToString();

// Legacy services
builder.Services.AddScoped<OrbitAI.Backend.Services.ISmartAIService, OrbitAI.Backend.Services.SmartAIService>();
builder.Services.AddScoped<OrbitAI.Backend.Services.IRecommendationService, OrbitAI.Backend.Services.RecommendationService>();
builder.Services.AddScoped<OrbitAI.Backend.Services.NLtoSQLService>();
builder.Services.AddScoped<OrbitAI.Backend.Services.SQLExecutorService>();
builder.Services.AddScoped<OrbitAI.Backend.Services.ResultToNLService>();

builder.Services.AddScoped<OrbitAI.Backend.Services.LocationService>();
builder.Services.AddScoped<OrbitAI.Backend.Services.IGeoMappingService, OrbitAI.Backend.Services.GeoMappingService>();



// Add Swagger/OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Add CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseCors("AllowAll");
app.MapControllers();

// Health check endpoint
app.MapGet("/health", () => new { Status = "Healthy", Timestamp = DateTime.UtcNow })
   .WithName("HealthCheck")
   .WithOpenApi();

app.Run();
