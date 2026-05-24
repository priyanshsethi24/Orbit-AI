# Quick Test Guide

## 1. Backend Setup
```bash
cd "D:\Chartered ERP\Orbit-AI\backend\OrbitAI.Backend"
dotnet restore
dotnet run
```

## 2. Frontend Setup
```bash
cd "D:\Chartered ERP\Orbit-AI\frontend"
pip install -r requirements.txt
python app.py
```

## 3. Test API Endpoints

### Health Check
```bash
curl http://localhost:5001/health
```

### Query Test
```bash
curl -X POST http://localhost:5001/api/aiquery/query \
  -H "Content-Type: application/json" \
  -d '{"question": "How many vehicles are registered?"}'
```

### Frontend Test
Open browser: http://localhost:3000

## 4. Environment Variables (Create .env files)

### Backend (.env in OrbitAI.Backend folder)
```
DATABASE_CONNECTION_STRING=Host=your-host.postgres.database.azure.com;Database=your-database;Username=your-username;Password=your-password;SSL Mode=Require;
AZURE_OPENAI_ENDPOINT=https://your-openai-resource.openai.azure.com/
AZURE_OPENAI_API_KEY=your-azure-openai-api-key
AZURE_OPENAI_DEPLOYMENT=your-deployment-name
```

### Frontend (.env in frontend folder)
```
BACKEND_URL=http://localhost:5001
SECRET_KEY=orbit-ai-secret-key
```

## 5. Quick Test Commands
```bash
# Test backend health
curl http://localhost:5001/health

# Test AI query
curl -X POST http://localhost:5001/api/aiquery/query -H "Content-Type: application/json" -d '{"question":"count vehicles"}'

# Test frontend
curl http://localhost:3000/health
```