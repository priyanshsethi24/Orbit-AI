# Orbit AI – Interview Prework Submission (Option 1)

---

## Section 1: Context (Brief)

### One-Paragraph Description

Orbit AI is a natural language interface I built for the Chartered ERP Vehicle Management System that allows fleet managers to query their PostgreSQL database using plain English instead of writing SQL. The system takes a user's question (e.g., "How many vehicles have expired insurance in Gujarat?"), generates a safe PostgreSQL query using Azure OpenAI, executes it against the live database, and returns both structured table data and an AI-generated natural language summary. It supports multi-language responses (English, Hindi, Gujarati), geo-mapping of vehicles via RTO codes, session-based conversational context for follow-up queries, CSV exports, and role-based access control.

### Primary Technical Constraints

- **Security-first SQL generation**: The system connects to a production ERP database, so every generated query must be a read-only SELECT — no mutations allowed. SQL injection prevention and table-level whitelisting are non-negotiable.
- **Schema rigidity**: The database has UUID-based foreign keys and status fields stored as UUIDs (not human-readable text), requiring the AI to use exact hardcoded UUID values for filtering rather than intuitive string matching.
- **Latency budget**: Fleet managers expect near-instant responses, but the pipeline involves 2-3 sequential LLM calls (SQL generation → execution → natural language summary + follow-up questions), creating a tension between response quality and speed.

---

## Section 2: Technical Implementation (Detailed)

### Architecture Diagram

```
┌─────────────────┐       ┌──────────────────────────┐       ┌─────────────────┐
│   Flask Frontend │──────▶│  .NET Core 8 Backend API  │──────▶│  PostgreSQL DB   │
│   (Python/HTML)  │◀──────│  (AIQueryController)      │◀──────│  (Chartered ERP) │
│   Port 3000      │       │  Port 5001                │       │                  │
└─────────────────┘       └────────────┬───────────────┘       └─────────────────┘
                                       │
                                       ▼
                           ┌───────────────────────┐
                           │   Azure OpenAI (GPT)   │
                           │   - SQL Generation     │
                           │   - NL Summary         │
                           │   - Follow-up Qs       │
                           └───────────────────────┘
```

The Flask frontend serves as a thin proxy and UI layer — it forwards user questions to the .NET backend and renders responses. The .NET backend is the brain: it classifies the query intent, constructs a constrained prompt with schema context and query pattern templates, calls Azure OpenAI to generate SQL, validates/executes the query via Dapper+Npgsql, then makes a second LLM call to produce a human-readable summary.

### Code Walk-Through: `GenerateSQLFromNaturalLanguage` (Critical Function)

This is the core function in `AIQueryController.cs` (~line 150-400) that converts natural language to safe SQL. Here's the logic flow:

```
User Question → Normalize → Identify Target Table → Classify Query Type → Select Pattern Template → Build Constrained Prompt → Call Azure OpenAI → Extract & Clean SQL
```

**Step 1: Question Normalization**
```csharp
question = NormalizeQuestion(question);
```
Maps informal phrases to canonical forms (e.g., "expired fitness" → "vehicles with expired fitness certificates"). This reduces LLM ambiguity.

**Step 2: Table Identification (Deterministic, not LLM)**
```csharp
if (questionLower.Contains("insurance")) targetTable = "insurance";
else if (questionLower.Contains("fitness")) targetTable = "fitness";
// ... etc
```
I deliberately made table selection keyword-based rather than LLM-driven. This prevents hallucinated table names (the LLM was generating `vehicle_maintenance` which doesn't exist). If no table matches, the function returns empty string → triggers a friendly error.

**Step 3: Query Pattern Selection**
Based on query type (renewal/pending/active) and output format (count vs. list vs. group-by), the function selects a pre-built SQL template with placeholders:
```sql
SELECT COUNT(*) AS renewalcount
FROM (
    SELECT DISTINCT ON (v.id) t.id
    FROM {targetTable} t
    JOIN vehicle_registration v ON v.id = t.vehicle_id
    WHERE LOWER(v.status) = 'active'
    {commonFilters}
    AND NOT EXISTS (...)
    [ONLY_ADD_DATE_FILTER_IF_MENTIONED]
    [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
) sub
```

**Step 4: Constrained LLM Call**
The LLM's job is reduced to: fill in the placeholders (date ranges, branch IDs) based on the user's question. The prompt includes exact branch UUID mappings and date format rules. Temperature is set to 0.1 for deterministic output.

**Step 5: SQL Extraction & Cleaning**
The response is parsed — first attempting JSON extraction (`{"sql": "..."}`) then falling back to regex-based SQL block extraction.

**Why this design?** The LLM is powerful but unreliable for exact SQL syntax. By constraining it to "fill in the blanks" rather than "write from scratch," I get 95%+ query accuracy vs. ~60% with unconstrained generation.

### Data Flow: Processing a Query End-to-End

```
1. User types: "List vehicles with expired insurance in Gujarat"
2. Flask POST /chat → forwards to .NET POST /api/aiquery/query
3. AIQueryController.ProcessNaturalQuery():
   a. GetOrCreateContext(sessionId) — retrieves conversation history
   b. EnhanceQuestionWithContext() — checks if follow-up, enhances if needed
   c. GenerateSQLFromNaturalLanguage():
      - NormalizeQuestion() → canonical form
      - Keyword match → targetTable = "insurance"
      - isRenewalQuery=true, isListQuery=true detected
      - Selects renewal+list pattern template
      - Builds prompt with branch filter rule for Gujarat UUID
      - Calls Azure OpenAI (temperature=0.1, max_tokens=1000)
      - Extracts SQL from JSON response
   d. ExecuteQuery(sql):
      - Validates starts with SELECT
      - Cleans remaining placeholders
      - Opens Npgsql connection (pooled, max 20)
      - Executes via Dapper QueryAsync
   e. GeoMapping: Extracts registration numbers → RTO codes → lat/lon
   f. GenerateAIOverview(): Second LLM call for natural language summary
   g. GenerateFollowUpQuestions(): Third LLM call for suggestions
4. Response JSON: {question, aiOverview, sqlQuery, tableData, rto_status, followUpQuestions}
5. Flask renders: summary card + data table + map markers + follow-up chips
```

---

## Section 3: Technical Decisions (Core)

### Decision 1: Template-Constrained LLM vs. Free-Form SQL Generation

**Choice**: Hybrid approach — deterministic table/pattern selection + LLM only for dynamic filter insertion.

**Alternatives considered**:
- Pure LLM generation (give schema, let it write full SQL)
- Pure rule-based (no LLM, just pattern matching + templates)
- Fine-tuned model on our specific queries

**Trade-offs**:
| | Gained | Lost |
|---|---|---|
| Accuracy | 95%+ correct queries (vs ~60% with free-form) | Flexibility for truly novel query types |
| Safety | Guaranteed SELECT-only, no hallucinated tables | Can't handle questions outside predefined patterns |
| Latency | Single LLM call for SQL (vs potential retry loops) | More code to maintain (pattern templates) |

**Why this won**: In production ERP, a wrong query is worse than no query. Fleet managers ask the same ~20 types of questions with variations in filters. The template approach handles 95% of real usage while the LLM handles the combinatorial explosion of filter combinations (date ranges × branches × departments × companies).

### Decision 2: .NET Backend + Python Frontend (Split Architecture)

**Choice**: .NET Core 8 for API/business logic, Python Flask as thin UI proxy.

**Alternatives considered**:
- Full Python (FastAPI + Flask)
- Full .NET (Razor Pages or Blazor)
- Node.js + React SPA

**Trade-offs**:
| | Gained | Lost |
|---|---|---|
| .NET for backend | Strong typing, excellent Npgsql/Dapper performance, Azure SDK native support | Team familiarity (most were Python-first) |
| Flask for frontend | Rapid UI iteration, simple templating, easy deployment | Extra network hop (Flask→.NET), two runtimes to manage |
| Split architecture | Independent scaling, clear separation of concerns | Deployment complexity, CORS configuration |

**Why this won**: The existing Chartered ERP ecosystem is .NET-based, so the backend needed to integrate with their auth/deployment pipeline. Flask was chosen for the frontend because the UI requirements were simple (single chat page) and Python's ecosystem made it trivial to add features like text-to-speech (gTTS) and rapid prototyping.

### Scaling Bottleneck & Mitigation

**Bottleneck**: In-memory conversation context (`static Dictionary<string, ConversationContext> _conversations`).

This is a static dictionary storing session state in the application process. Problems:
1. Memory grows unbounded with sessions
2. Lost on app restart
3. Can't scale horizontally (sticky sessions required)

**Mitigation strategy** (what I'd implement for production scale):
- **Short-term**: Add TTL-based eviction (remove contexts older than 30 minutes), cap at 1000 sessions
- **Medium-term**: Move to Redis for distributed session state — preserves the conversational context across multiple backend instances and survives restarts
- **Long-term**: Implement proper session management with the ERP's existing auth token system, store context in PostgreSQL with the user's session ID

---

## Section 4: Learning & Iteration (Concise)

### Technical Mistake: Trusting the LLM for Table Names

Early in development, I gave the LLM full schema context and let it generate complete SQL queries. It would confidently generate queries referencing `vehicle_maintenance`, `service_records`, and `replacement` — tables that don't exist in our schema. These queries would hit the database and throw "relation does not exist" errors.

**What I learned**: LLMs hallucinate with high confidence, especially for structured outputs. The fix was making table selection deterministic (keyword-based) and explicitly listing "TABLES THAT DO NOT EXIST - NEVER USE" in the prompt. More broadly: use LLMs for what they're good at (understanding intent, filling parameters) and use code for what requires precision (table names, JOIN structures, security filters).

### What I'd Do Differently Today

**Replace the monolithic `GenerateSQLFromNaturalLanguage` function with a pipeline architecture.**

Currently, this single 250+ line function handles normalization, classification, pattern selection, prompt building, and response parsing. It's become hard to test and extend.

I'd restructure it as:
```
QuestionNormalizer → IntentClassifier → PatternSelector → PromptBuilder → LLMCaller → SQLExtractor → SQLValidator
```

Each stage would be independently testable, and adding a new query type would mean adding a new pattern class rather than adding more `if/else` branches to a growing function. I'd also add a caching layer (Redis) for repeated queries — fleet managers often ask the same questions daily ("how many vehicles have expired insurance?"), and caching the SQL+results for 5 minutes would eliminate redundant LLM calls and database hits.

---

## Project Links

- **Repository**: `https://dev.azure.com/jvsgrp/Chartered-ERP/_git/Orbit-AI`
- **Tech Stack**: .NET 8 + Python Flask + PostgreSQL + Azure OpenAI + Dapper + Npgsql
- **Key Files**:
  - `backend/OrbitAI.Backend/Controllers/AIQueryController.cs` — Core query processing
  - `backend/OrbitAI.Backend/Services/SecureSQLService.cs` — SQL validation & sanitization
  - `backend/OrbitAI.Backend/Services/SchemaAwareAIService.cs` — RBAC-aware AI service
  - `frontend/app.py` — Flask UI proxy with TTS support
