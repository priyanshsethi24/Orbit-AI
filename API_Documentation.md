# Orbit AI - API Documentation

## Overview
Orbit AI Backend provides REST APIs for natural language query processing, converting user questions into PostgreSQL queries and returning intelligent insights from the Chartered ERP database.

## Base URL
```
http://localhost:5001/api
```

## Authentication
Currently no authentication required (development mode)

---

## API Endpoints

### 1. AI Query Controller (`/api/aiquery`)

#### POST `/api/aiquery/query`
**Primary AI Query Processing Endpoint**

Processes natural language questions and returns AI-generated responses with SQL queries and data.

**Request Body:**
```json
{
  "question": "Show me all vehicles with expired fitness certificates"
}
```

**Response:**
```json
{
  "question": "Show me all vehicles with expired fitness certificates",
  "aiOverview": "Found 5 vehicles with expired fitness certificates that need immediate renewal",
  "sqlQuery": "SELECT vr.registration_no, f.fitness_no, f.end_date FROM vehicle_registration vr JOIN fitness f ON vr.id = f.vehicle_id WHERE f.end_date < CURRENT_DATE AND vr.tenant_id = :tenant_id;",
  "tableData": [
    {
      "registration_no": "HR01AB1234",
      "fitness_no": "FIT001",
      "end_date": "2024-01-15"
    }
  ],
  "followUpQuestions": [
    "Show me fitness certificates expiring in next 30 days",
    "List all vehicles with multiple expired documents"
  ],
  "success": true
}
```

**Supported Query Types:**
- Vehicle registration queries
- Document expiry tracking (fitness, insurance, PUC, permits)
- User management queries
- Revenue and financial reports
- Compliance status checks

#### GET `/api/aiquery/examples`
**Get Example Queries**

Returns predefined example queries users can try.

**Response:**
```json
{
  "examples": [
    "Show me all vehicles with expired PUC certificates including registration numbers and expiry dates",
    "Count total number of vehicles grouped by state with percentage breakdown",
    "Find all insurance policies that are expiring in the next 30 days with vehicle details"
  ],
  "success": true
}
```

#### POST `/api/aiquery/validate`
**Validate Query Syntax**

Validates if a natural language question can be converted to valid SQL.

**Request Body:**
```json
{
  "question": "Show me expired insurance policies"
}
```

**Response:**
```json
{
  "query": "SELECT vr.registration_no, i.policy_no, i.end_date FROM vehicle_registration vr JOIN insurance i ON vr.id = i.vehicle_id WHERE i.end_date < CURRENT_DATE;",
  "valid": true,
  "success": true
}
```

---

### 2. AI Controller (`/api/ai`)

#### POST `/api/ai/chat`
**Legacy Chat Endpoint**

Provides basic chat functionality with predefined responses.

**Request Body:**
```json
{
  "question": "Show me vehicle registrations today"
}
```

**Response:**
```json
{
  "answer": "{\"answer\":\"Processing query with enhanced schema-aware prompt: Show me vehicle registrations today\",\"hasQuery\":true,\"hasData\":true,\"sqlQuery\":\"SELECT COUNT(DISTINCT a.vehicle_id) as total_vehicles FROM aitp_detail a WHERE a.status = 'ACTIVE';\",\"tableData\":[{\"total_vehicles\":125}],\"count\":1}",
  "recommendations": [
    "Show vehicles with expired fitness certificates",
    "List vehicles by registration date"
  ]
}
```

#### POST `/api/ai/recommendations`
**Get Query Recommendations**

Returns contextual suggestions based on user input.

**Request Body:**
```json
{
  "question": "vehicle"
}
```

**Response:**
```json
{
  "recommendations": [
    "Show vehicles with expired fitness certificates",
    "List vehicles by registration date",
    "Count active vehicles by city",
    "Show vehicles with insurance expiring soon"
  ],
  "success": true
}
```

---

### 3. Test Controller (`/api/test`)

#### GET `/api/test/connection`
**Test Database Connection**

Verifies database connectivity.

**Response:**
```json
{
  "status": "Connected successfully",
  "database": "chartered_erp"
}
```

#### GET `/api/test/tables`
**List Database Tables**

Returns all tables in the public schema.

**Response:**
```json
{
  "tables": [
    "vehicle_registration",
    "insurance",
    "fitness",
    "permit",
    "puc",
    "mvtax",
    "user"
  ]
}
```

#### GET `/api/test/data/{tableName}`
**Get Sample Table Data**

Returns sample data from specified table.

**Example:** `/api/test/data/vehicle_registration`

**Response:**
```json
{
  "table": "vehicle_registration",
  "sampleData": [
    {
      "id": "123e4567-e89b-12d3-a456-426614174000",
      "registration_no": "HR01AB1234",
      "status": "ACTIVE"
    }
  ],
  "count": 1
}
```

#### GET `/api/test/schema/{tableName}`
**Get Table Schema**

Returns column information for specified table.

**Example:** `/api/test/schema/vehicle_registration`

**Response:**
```json
{
  "table": "vehicle_registration",
  "columns": [
    {
      "name": "id",
      "type": "uuid",
      "nullable": "NO"
    },
    {
      "name": "registration_no",
      "type": "character varying",
      "nullable": "YES"
    }
  ]
}
```

---

## Database Schema Context

### Core Tables
- **vehicle_registration**: Vehicle registration details
- **insurance**: Vehicle insurance policies
- **fitness**: Fitness certificates
- **permit**: Vehicle permits
- **puc**: Pollution Under Control certificates
- **mvtax**: Motor vehicle tax records
- **user**: System users

### Key Relationships
- All document tables link to `vehicle_registration` via `vehicle_id`
- Status values: 'ACTIVE', 'INACTIVE'
- Date fields: `start_date`, `end_date`, `created_at`

---

## AI Query Processing Features

### Natural Language Understanding
- Converts plain English to PostgreSQL queries
- Handles complex joins and relationships
- Supports date-based filtering
- Manages tenant-based data isolation

### Query Types Supported
1. **Document Expiry Queries**
   - "Show expired fitness certificates"
   - "Insurance expiring in 30 days"

2. **Vehicle Management**
   - "Total active vehicles"
   - "Vehicles registered today"

3. **Compliance Reports**
   - "Vehicles with multiple expired documents"
   - "Compliance status by vehicle type"

4. **Financial Queries**
   - "Revenue this month"
   - "Premium amounts above threshold"

### AI Response Format
- **aiOverview**: Natural language summary
- **sqlQuery**: Generated PostgreSQL query
- **tableData**: Query results (limited to 50 records)
- **followUpQuestions**: Contextual suggestions

---

## Error Handling

### Common Error Responses
```json
{
  "error": "Failed to generate SQL query: Invalid question format",
  "success": false
}
```

### HTTP Status Codes
- `200 OK`: Successful request
- `400 Bad Request`: Invalid request format
- `500 Internal Server Error`: Server processing error

---

## Configuration Requirements

### Azure OpenAI Settings
```json
{
  "AzureOpenAI": {
    "Endpoint": "https://your-openai-endpoint.openai.azure.com/",
    "ApiKey": "your-api-key",
    "DeploymentName": "your-deployment-name"
  }
}
```

### Database Connection
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=chartered_erp;Username=user;Password=password"
  }
}
```

---

## Usage Examples

### Frontend Integration
```javascript
// Send natural language query
const response = await fetch('/api/aiquery/query', {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ question: 'Show expired insurance policies' })
});

const data = await response.json();
console.log(data.aiOverview); // AI summary
console.log(data.tableData);  // Query results
```

### Query Validation
```javascript
// Validate query before execution
const validation = await fetch('/api/aiquery/validate', {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ question: 'Invalid query format' })
});

const result = await validation.json();
if (result.valid) {
  // Proceed with query
}
```

---

## Performance Notes

- Queries are limited to SELECT statements only for security
- Results are capped at 50 records to prevent large responses
- AI responses include disclaimer about potential inaccuracies
- Database connections are properly disposed after use

---

## Security Features

- SQL injection prevention through parameterized queries
- Tenant-based data isolation
- Read-only database access
- Query result sanitization
- AI disclaimer for user awareness