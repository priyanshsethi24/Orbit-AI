# Orbit AI - Quick Start Guide

## Step 1: Setup .NET Backend

### Create Project
```bash
cd "d:\Chartered ERP\Orbit-AI\backend"
dotnet new webapi -n OrbitAI.Backend
cd OrbitAI.Backend
```

### Install Packages
```bash
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
dotnet add package OpenAI --version 1.7.2
dotnet add package Microsoft.AspNetCore.Cors
```

### Create Basic Structure
1. **Controllers/AIController.cs**
2. **Services/LLMService.cs** 
3. **Models/ChatModels.cs**
4. **Data/ERPDbContext.cs**

## Step 2: Setup Flask Frontend

### Create Virtual Environment
```bash
cd "d:\Chartered ERP\Orbit-AI\frontend"
python -m venv venv
venv\Scripts\activate
```

### Install Dependencies
```bash
pip install Flask requests python-dotenv
```

### Create Files
1. **app.py** - Main Flask application
2. **templates/chat.html** - Chat interface
3. **static/style.css** - Styling
4. **.env** - Environment variables

## Step 3: Database Connection

### Connection String (appsettings.json)
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=your_server;Database=your_erp_db;Trusted_Connection=true;"
  },
  "OpenAI": {
    "ApiKey": "your_openai_key"
  }
}
```

## Step 4: Run Applications

### Backend (.NET)
```bash
cd backend/OrbitAI.Backend
dotnet run
```
*Runs on: http://localhost:5001*

### Frontend (Flask)
```bash
cd frontend
python app.py
```
*Runs on: http://localhost:3000*

## Step 5: Test the System

### Sample Questions
- "How many vehicles registered today?"
- "Show me expired PUC certificates"
- "What's the total revenue this month?"

## Next Steps
1. Configure database connection
2. Add OpenAI API key
3. Test basic chat functionality
4. Enhance with more complex queries