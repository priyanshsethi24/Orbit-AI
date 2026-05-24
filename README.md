# Orbit AI - Chartered ERP Assistant

Orbit AI is an intelligent assistant for the Chartered ERP Vehicle Management System. It enables users to interact with their ERP database using natural language queries, automatically converting questions into PostgreSQL queries and providing intelligent insights.

## Key Features
- **Natural Language Processing**: Ask questions in plain English about your vehicle data
- **Smart SQL Generation**: Automatically converts natural language to PostgreSQL queries
- **Real-time Data Access**: Direct connection to your Chartered ERP database
- **Interactive Chat Interface**: User-friendly web interface for seamless interaction
- **Comprehensive Vehicle Management**: Handle permits, fitness certificates, insurance, and more

# Getting Started

## Prerequisites
- .NET 8.0 SDK
- Python 3.8+
- PostgreSQL database
- Azure OpenAI API access

## Installation Process

### 1. Clone the Repository
```bash
git clone https://dev.azure.com/jvsgrp/Chartered-ERP/_git/Orbit-AI
cd Orbit-AI
```

### 2. Backend Setup (.NET)
```bash
cd backend/OrbitAI.Backend
dotnet restore
dotnet build
```

### 3. Frontend Setup (Python Flask)
```bash
cd frontend
pip install -r requirements.txt
```

### 4. Configuration
Update `appsettings.json` with your database and Azure OpenAI credentials:
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Your PostgreSQL connection string"
  },
  "AzureOpenAI": {
    "Endpoint": "Your Azure OpenAI endpoint",
    "ApiKey": "Your API key",
    "DeploymentName": "Your deployment name"
  }
}
```

## Software Dependencies

### Backend (.NET)
- ASP.NET Core 8.0
- Dapper (Database access)
- Npgsql (PostgreSQL driver)
- Azure OpenAI SDK

### Frontend (Python)
- Flask 2.3+
- Requests
- Python-dotenv

# Build and Test

## Running the Application

### Start Backend
```bash
cd backend/OrbitAI.Backend
dotnet run
```
Backend will run on `http://localhost:5001`

### Start Frontend
```bash
cd frontend
python app.py
```
Frontend will run on `http://localhost:3000`

## Testing

### Test Backend Connectivity
```bash
python test_backend.py
```

### Example Queries
- "Show me all vehicles with expired fitness certificates"
- "List insurance policies expiring in next 30 days"
- "Count vehicles by state"
- "Find all active permits for commercial vehicles"

## API Reference

### Main Endpoints
- `POST /api/aiquery/query` - Process natural language queries
- `GET /api/aiquery/examples` - Get example queries
- `POST /api/aiquery/validate` - Validate query syntax

# Contribute

## Development Guidelines
1. **Code Style**: Follow C# and Python best practices
2. **Database Safety**: Only SELECT queries allowed for security
3. **Error Handling**: Implement comprehensive error handling
4. **Documentation**: Update README for any new features

## Contributing Process
1. Create a feature branch from `main`
2. Make your changes with appropriate tests
3. Update documentation if needed
4. Submit a pull request with detailed description

## Project Structure
```
Orbit-AI/
├── backend/OrbitAI.Backend/     # .NET Core API
├── frontend/                    # Python Flask UI
├── chartered_llm_prompt.txt     # AI prompt template
└── README.md                    # This file
```

## Support
For issues and questions, please use the project's issue tracker or contact the development team.