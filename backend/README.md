# Orbit AI Backend (.NET Core)

## Quick Start

### 1. Create New .NET Project
```bash
dotnet new webapi -n OrbitAI.Backend
cd OrbitAI.Backend
```

### 2. Install Required Packages
```bash
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
dotnet add package OpenAI
dotnet add package Swashbuckle.AspNetCore
dotnet add package Microsoft.AspNetCore.Authentication.JwtBearer
```

### 3. Key Files to Create

#### Controllers/AIController.cs
```csharp
[ApiController]
[Route("api/[controller]")]
public class AIController : ControllerBase
{
    private readonly ILLMService _llmService;
    private readonly IDataService _dataService;

    [HttpPost("chat")]
    public async Task<IActionResult> Chat([FromBody] ChatRequest request)
    {
        var response = await _llmService.ProcessQuestionAsync(request.Question);
        return Ok(response);
    }
}
```

#### Services/LLMService.cs
```csharp
public class LLMService : ILLMService
{
    public async Task<ChatResponse> ProcessQuestionAsync(string question)
    {
        // 1. Analyze question intent
        // 2. Generate SQL query
        // 3. Execute on database
        // 4. Format response
        // 5. Return AI-powered answer
    }
}
```

### 4. Database Connection
- Reuse existing ERP database connection
- Add AI-specific tables for chat history
- Implement query caching

### 5. AI Integration Options

#### Option A: OpenAI API
```csharp
var client = new OpenAIClient("your-api-key");
var response = await client.GetChatCompletionsAsync(messages);
```

#### Option B: Azure OpenAI
```csharp
var client = new OpenAIClient(endpoint, credential);
var response = await client.GetChatCompletionsAsync(deploymentName, messages);
```

### 6. Sample Endpoints
- `POST /api/ai/chat` - Process user questions
- `GET /api/ai/history` - Get chat history
- `POST /api/ai/feedback` - Submit response feedback
- `GET /api/ai/suggestions` - Get question suggestions