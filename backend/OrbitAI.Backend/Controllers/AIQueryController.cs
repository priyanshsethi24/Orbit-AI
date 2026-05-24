using Microsoft.AspNetCore.Mvc;
using Npgsql;
using Dapper;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OrbitAI.Backend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AIQueryController : ControllerBase
    {
        private readonly IConfiguration _config;
        private readonly string _connectionString;
        private readonly HttpClient _httpClient;
        private readonly OrbitAI.Backend.Services.IGeoMappingService _geoMappingService;
        private static readonly Dictionary<string, ConversationContext> _conversations = new();

        public AIQueryController(IConfiguration config, HttpClient httpClient, OrbitAI.Backend.Services.IGeoMappingService geoMappingService)
        {
            _config = config;
            _connectionString = _config.GetConnectionString("DefaultConnection");
            _httpClient = httpClient;
            _geoMappingService = geoMappingService;
        }

        [HttpPost("query")]
        public async Task<IActionResult> ProcessNaturalQuery([FromBody] QueryRequest request)
        {
            try
            {
                Console.WriteLine($"Processing question: {request.Question}");
                
                var sessionId = request.SessionId ?? "default";
                var context = GetOrCreateContext(sessionId);
                
                var contextualQuestion = await EnhanceQuestionWithContext(request.Question, context);
                Console.WriteLine($"Contextual question: {contextualQuestion}");
                
                var sqlQuery = await GenerateSQLFromNaturalLanguage(contextualQuestion);
                Console.WriteLine($"Generated SQL: {sqlQuery}");
                
                if (string.IsNullOrEmpty(sqlQuery) || sqlQuery.Trim().Length == 0)
                {
                    // Try fallback query generation
                    sqlQuery = GenerateFallbackQuery(request.Question);
                    Console.WriteLine($"Fallback SQL: {sqlQuery}");
                }
                
                if (string.IsNullOrEmpty(sqlQuery) || sqlQuery.Trim().Length == 0)
                {
                    return Ok(new {
                        question = request.Question,
                        aiOverview = "Sorry, I am not able to answer this question. Please ask again.",
                        sqlQuery = "",
                        tableData = new object[0],
                        followUpQuestions = GetDefaultFollowUpQuestions(request.Question, request.Language),
                        success = false
                    });
                }
                
                var results = await ExecuteQuery(sqlQuery);
                var aiOverview = await GenerateAIOverview(request.Question, results, request.Language);
                Console.WriteLine($"results type: {results?.GetType().FullName}");

                
                // var rtoMap = LoadRtoMap();

                // Dictionary mapping RTO codes to city names
                var rtoCodeToCity = _geoMappingService.GetRtoCodeToCity();



                var rtoStatusList = new List<object>();
                Console.WriteLine("Before the condition");

                if (results is IEnumerable<object> objList)
                {
                    Console.WriteLine($"Detected results as IEnumerable<object>, count: {objList.Count()}");

                    foreach (var item in objList)
                    {
                        string regNo = null;

                        // Case 1: Dictionary<string, object>
                        if (item is Dictionary<string, object> dict)
                        {
                            if (dict.TryGetValue("Registration Number", out var regNoObj))
                            {
                                regNo = regNoObj?.ToString();
                            }
                        }
                        // Case 2: ExpandoObject or dynamic type
                        else if (item is IDictionary<string, object> expando)
                        {
                        
                            var key = expando.Keys.FirstOrDefault(k =>
                                string.Equals(k, "Registration Number", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(k, "registration_no", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(k, "RegistrationNumber", StringComparison.OrdinalIgnoreCase));

                            if (key != null)
                            {
                                regNo = expando[key]?.ToString();
                            }
                        }
                        else
                        {
                            Console.WriteLine($"⚠️ Unrecognized row type: {item.GetType().FullName}");
                        }

                        if (!string.IsNullOrEmpty(regNo) && regNo.Length >= 4)
                        {
                            var rtoCode = regNo.Substring(0, 4);
                            rtoCode = rtoCode.Contains("-") ? rtoCode : rtoCode.Insert(2, "-"); // Normalize GJ18 -> GJ-18

                            if (rtoCodeToCity.TryGetValue(rtoCode, out var cityData))
                            {
                                rtoStatusList.Add(new
                                {
                                    RegistrationNumber = regNo,
                                    RTOCode = rtoCode,
                                    City = cityData.City,
                                    Latitude = cityData.Lat,
                                    Longitude = cityData.Lon
                                });
                            }
                            else
                            {
                                rtoStatusList.Add(new
                                {
                                    RegistrationNumber = regNo,
                                    RTOCode = rtoCode,
                                    City = "Unknown",
                                    Latitude = 0.0,
                                    Longitude = 0.0
                                });
                            }
                        }
                    }

                    Console.WriteLine($"✅ Extracted {rtoStatusList.Count} RTO entries with city names");
                }
                else
                {
                    Console.WriteLine($"Unexpected results type: {results?.GetType().FullName}");
                }



                // Update context with enhanced metadata
                context.LastQuery = request.Question;
                context.LastSqlQuery = sqlQuery;
                context.LastResults = results;
                context.LastTimestamp = DateTime.UtcNow;
                context.LastQueryType = DetermineQueryType(request.Question);
                context.QueryMetadata["resultCount"] = ((System.Collections.IEnumerable)results).Cast<object>().Count();
                
                string[] followUpQuestions = new string[0];
                try
                {
                    followUpQuestions = await GenerateFollowUpQuestions(request.Question, results, request.Language);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error generating follow-up questions: {ex.Message}");
                }
                
                return Ok(new { 
                    question = request.Question,
                    aiOverview = aiOverview,
                    sqlQuery = sqlQuery,
                    rto_status = rtoStatusList,
                    tableData = results,
                    followUpQuestions = followUpQuestions.Length > 0 ? followUpQuestions : GetDefaultFollowUpQuestions(request.Question, request.Language),
                    success = true 
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error processing query: {ex.Message}");
                
                // Return friendly error message instead of technical details
                var friendlyMessage = GetFriendlyErrorMessage(ex.Message, request.Language);
                
                return Ok(new {
                    question = request.Question,
                    aiOverview = friendlyMessage,
                    sqlQuery = "",
                    tableData = new object[0],
                    followUpQuestions = GetDefaultFollowUpQuestions(request.Question, request.Language),
                    success = false
                });
            }
        }
        
        [HttpPost("export-csv")]
        public async Task<IActionResult> ExportToCsv([FromBody] ExportRequest request)
        {
            try
            {
                if (string.IsNullOrEmpty(request.SqlQuery))
                {
                    return BadRequest(new { error = "SQL query is required for export", success = false });
                }
                
                var results = await ExecuteQuery(request.SqlQuery);
                var csvContent = ConvertToCsv(results);
                
                var fileName = $"orbit_ai_export_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
                
                return File(
                    System.Text.Encoding.UTF8.GetBytes(csvContent),
                    "text/csv",
                    fileName
                );
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message, success = false });
            }
        }
        
        [HttpGet("last-query-rto-codes")]
        public IActionResult GetLastQueryRTOCodes([FromQuery] string sessionId = "default")
        {
            try
            {
                // Get conversation context for the session
                if (!_conversations.TryGetValue(sessionId, out var context) || context.LastResults == null)
                {
                    return Ok(new
                    {
                        tableData = new object[0],
                        success = false,
                        message = "No previous query found for this session."
                    });
                }

                // Cast LastResults to List<Dictionary<string, object>>
                var lastResults = context.LastResults as List<Dictionary<string, object>>;
                if (lastResults == null)
                {
                    return Ok(new
                    {
                        tableData = new object[0],
                        success = false,
                        message = "Invalid data format for last results."
                    });
                }

                // Extract Registration Number and RTO Code (first 4 characters)
                var rtoData = lastResults
                    .Select(row =>
                    {
                        row.TryGetValue("Registration Number", out var regNoObj);
                        var regNo = regNoObj?.ToString() ?? "";
                        return new
                        {
                            RegistrationNumber = regNo,
                            RTOCode = regNo.Length >= 4 ? regNo.Substring(0, 4) : regNo
                        };
                    })
                    .ToList();

                return Ok(new
                {
                    tableData = rtoData,
                    success = true
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error extracting RTO codes: {ex.Message}");
                return Ok(new
                {
                    tableData = new object[0],
                    success = false,
                    message = "Failed to extract RTO codes."
                });
            }
        }
        private static Dictionary<string, (string City, string State)> _rtoMap;

        private Dictionary<string, (string City, string State)> LoadRtoMap()
        {
            if (_rtoMap != null && _rtoMap.Count > 0)
                return _rtoMap;

            var filePath = Path.Combine(AppContext.BaseDirectory, "data", "RTO.csv");
            var map = new Dictionary<string, (string City, string State)>(StringComparer.OrdinalIgnoreCase);

            if (!System.IO.File.Exists(filePath))
            {
                Console.WriteLine($"⚠️ RTO CSV not found at: {filePath}");
                return map;
            }

            var lines = System.IO.File.ReadAllLines(filePath);
            Console.WriteLine(lines);
            foreach (var line in lines.Skip(1)) // skip header
            {
                var parts = line.Split(',');
                if (parts.Length >= 3)
                {
                    var code = parts[0].Trim();
                    var place = parts[1].Trim();
                    var state = parts[2].Trim();
                    if (!map.ContainsKey(code))
                        map[code] = (place, state);
                }
            }

            _rtoMap = map;
            Console.WriteLine($"✅ Loaded {map.Count} RTO entries from CSV");
            return _rtoMap;
        }



        private string ConvertToCsv(object data)
        {
            var results = ((System.Collections.IEnumerable)data).Cast<dynamic>().ToList();
            if (!results.Any()) return "No data available";

            var csv = new System.Text.StringBuilder();

            // Get headers from first row
            var firstRow = results.First() as IDictionary<string, object>;
            if (firstRow != null)
            {
                // Format headers: remove underscores, use proper case
                var formattedHeaders = firstRow.Keys.Select(FormatColumnHeader);
                csv.AppendLine(string.Join(",", formattedHeaders));

                // Add data rows
                foreach (var row in results)
                {
                    var rowDict = row as IDictionary<string, object>;
                    if (rowDict != null)
                    {
                        csv.AppendLine(string.Join(",", rowDict.Values.Select(v => v?.ToString() ?? "")));
                    }
                }
            }

            return csv.ToString();
        }
        
        private string FormatColumnHeader(string columnName)
        {
            return columnName
                .Replace("_", " ")
                .Replace("  ", " ")
                .Trim()
                .Split(' ')
                .Select(word => char.ToUpper(word[0]) + word.Substring(1).ToLower())
                .Aggregate((a, b) => a + " " + b);
        }

        private async Task<string> GenerateSQLFromNaturalLanguage(string question)
        {
            question = NormalizeQuestion(question);
            
            // Pre-identify table based on keywords
            var questionLower = question.ToLower();
            string targetTable = "";

            if (questionLower.Contains("authorization"))
                targetTable = "authorization_detail";
            else if (questionLower.Contains("aitp"))
                targetTable = "aitp_detail";
            else if (questionLower.Contains("mv tax") || questionLower.Contains("mvtax"))
                targetTable = "mvtax";
            else if (questionLower.Contains("insurance"))
                targetTable = "insurance";
            else if (questionLower.Contains("fitness"))
                targetTable = "fitness";
            else if (questionLower.Contains("puc"))
                targetTable = "puc";
            else if (questionLower.Contains("permit"))
                targetTable = "permit";
            else if (questionLower.Contains("client contract"))
                targetTable = "client_contract";
            else if (questionLower.Contains("vehicles"))
                targetTable = "vehicle_registration";
            
            
            // If no specific table identified, return empty to trigger error
            if (string.IsNullOrEmpty(targetTable))
            {
                return "";
            }
            
            var schemaContext = GetEnhancedSchemaContext();
            var queryPatterns = GetQueryPatterns();
            
            var isRenewalQuery = questionLower.Contains("renewal");
            var isPendingQuery = questionLower.Contains("pending") || questionLower.Contains("missing");
            var isListQuery = questionLower.Contains("list") || questionLower.Contains("show") || questionLower.Contains("display") || questionLower.Contains("details");
            var isPendingFileQuery = questionLower.Contains("pending file") || questionLower.Contains("missing file");

            var queryType = isRenewalQuery ? "renewal" : (isPendingQuery ? "pending" : "active");
            var countColumn = isRenewalQuery ? "renewalcount" : (isPendingQuery ? "pendingcount" : "activecount");

            bool includePuc = questionLower.Contains("puc");
            bool includePermit = questionLower.Contains("permit");
            bool includeFitness = questionLower.Contains("fitness");

            var isGroupByBranch = questionLower.Contains("across") || questionLower.Contains("branch-wise") || 
                         questionLower.Contains("per branch") || questionLower.Contains("by branch");
    var isGroupByDepartment = questionLower.Contains("department-wise") || questionLower.Contains("per department") ||
                             questionLower.Contains("across department") || questionLower.Contains("by department");
    var isGroupByDivision = questionLower.Contains("division-wise") || questionLower.Contains("per division") ||
                           questionLower.Contains("across division") || questionLower.Contains("by division");
    var isGroupByCompany = questionLower.Contains("company-wise") || questionLower.Contains("per company") ||
                          questionLower.Contains("across company") || questionLower.Contains("by company");
    
    // Branch names
    var hasBranchName = questionLower.Contains("odisha") || questionLower.Contains("gujarat") || 
                       questionLower.Contains("madhya pradesh") || questionLower.Contains("arunachal pradesh") || 
                       questionLower.Contains("assam");
    
    // Department names
    var hasDepartmentName = questionLower.Contains("intercity") || questionLower.Contains("intracity") ||
                           questionLower.Contains("school") || questionLower.Contains("staff") ||
                           questionLower.Contains("branch") || questionLower.Contains("tourist") ||
                           questionLower.Contains("goods loading") || questionLower.Contains("not-classified");
    
    // Division names
    var hasDivisionName = questionLower.Contains("commercial") || questionLower.Contains("non commercial");
    
    // Company names
    var hasCompanyName = questionLower.Contains("chartered speed") || questionLower.Contains("chartered bus") ||
                        questionLower.Contains("aictsl") || questionLower.Contains("chartered greentech") ||
                        questionLower.Contains("cnem transport") || questionLower.Contains("chartered bike") ||
                        questionLower.Contains("pratapsinh malubhai") || questionLower.Contains("chiripal") ||
                        questionLower.Contains("pankaj gandhi");

            string commonFilters = $@"
                AND v.rto_status NOT IN (
                    '60b5083f-d17b-4c19-946a-da3b809a4ea5',
                    'a51d970e-05b3-4a69-9bfb-31d55914ebf2'
                )
                AND v.current_status NOT IN (
                    '30a51fe2-7bfc-11ef-8dbd-debc78dc4774',
                    'af105f46-b61b-11ef-9cd2-0242ac120002'
                )";
            
            string queryPattern;
            if (isRenewalQuery)
            {
                if (isListQuery)
                {
                    Console.WriteLine("-1111111111111");
                    var docNumberField = GetDocNumberField(targetTable);
                    queryPattern = $@"SELECT DISTINCT ON (v.id) 
    v.registration_no AS ""Registration Number"",
    t.{docNumberField} AS ""Document Number"",
    t.end_date AS ""Expiry Date"",
    t.status AS ""Status"",
    t.end_date AS ""Expiry Date"",
    COALESCE(vt.value, v.vehicle_type::text) AS ""Vehicle Type"",,
FROM vehicle_registration v
JOIN {targetTable} t ON t.vehicle_id = v.id
LEFT JOIN static_general_master vt
  ON v.vehicle_type = vt.id
WHERE LOWER(v.status) = 'active'
          {commonFilters}
    /* Dont skip this commonFilters variable in any query , it is compulsory*/ 
  AND EXISTS (SELECT 1 FROM {targetTable} t2 WHERE t2.vehicle_id = v.id)
      AND NOT EXISTS (
          SELECT 1 FROM {targetTable} t2
          WHERE t2.vehicle_id = v.id
            AND LOWER(t2.status) <> 'inactive'
      )
  AND LOWER(t.status) = 'inactive'
  [ONLY_ADD_DATE_FILTER_IF_MENTIONED]
  [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
ORDER BY v.id, t.end_date DESC";
                }
                else
                {

                    Console.WriteLine(targetTable);

                    if (targetTable == "client_contract")
                    {
                        // ✅ Normal case: fitness, insurance, permit, etc.

                        Console.WriteLine("renewal");
                        // ✅ Special case: client_contract
                        queryPattern = $@"
SELECT COUNT(*) AS {countColumn}
FROM (
    SELECT DISTINCT ON (t.id) t.id
    FROM client_contract t
    WHERE LOWER(t.status) = 'inactive'
      [ONLY_ADD_DATE_FILTER_IF_MENTIONED]
      [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
    ORDER BY t.id, t.end_date DESC
) sub;";

                    }
                    else
                    {

                        Console.WriteLine("renewal1");
                        
                        queryPattern = $@"
SELECT COUNT(*) AS {countColumn}
FROM (
    SELECT DISTINCT ON (v.id) t.id
    FROM {targetTable} t
    JOIN vehicle_registration v ON v.id = t.vehicle_id
    WHERE LOWER(v.status) = 'active'
          {commonFilters}
    /* Dont skip this commonFilters variable in any query*/ 
      AND EXISTS (SELECT 1 FROM {targetTable} t2 WHERE t2.vehicle_id = v.id)
      AND NOT EXISTS (
          SELECT 1 FROM {targetTable} t2
          WHERE t2.vehicle_id = v.id
            AND LOWER(t2.status) <> 'inactive'
      )
      AND LOWER(t.status) = 'inactive'
      [ONLY_ADD_DATE_FILTER_IF_MENTIONED]
    GROUP BY sg_branch.value
    ORDER BY {countColumn} DESC
    
) sub
";
                    }

                }
            }

            else if (isPendingQuery)
            {
                var docReqField = GetDocReqField(targetTable);
                var docNumberField = GetDocNumberField(targetTable);
                if (isListQuery)
                {
                    Console.WriteLine("1");
                    queryPattern = $@"SELECT 
  v.registration_no AS ""Registration Number"",
  sb.city_name as ""city_name"",
  COALESCE(vt.value, v.vehicle_type::text) AS ""Vehicle Type"",
  COALESCE(sb.name, v.branch::text) AS ""Branch"",
  CASE 
    WHEN t.vehicle_id IS NULL THEN ""Pending Document""
    ELSE ""Incomplete Document""
  END AS ""Status""
FROM vehicle_registration v
LEFT JOIN {targetTable} t
  ON v.id = t.vehicle_id
  AND v.branch = t.branch         
LEFT JOIN mst_branch sb
  ON v.branch = sb.id
LEFT JOIN static_general_master vt
  ON v.vehicle_type = vt.id
WHERE v.{docReqField} = TRUE
  AND LOWER(v.status) = 'active'
  {commonFilters}
   /* Dont skip this commonFilters variable in any query*/ 
   [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
  AND (t.vehicle_id IS NULL OR t.{docNumberField} IS NULL)
  
ORDER BY v.registration_no;
";
                }
                else
                {
                    Console.WriteLine("2");
                    queryPattern = $@"SELECT COUNT(*) AS {countColumn}
FROM vehicle_registration v
LEFT JOIN {targetTable} t
  ON v.id = t.vehicle_id
  AND v.branch = t.branch
WHERE v.{docReqField} = TRUE
  AND LOWER(v.status) = 'active'
  AND v.rto_status NOT IN (
        '60b5083f-d17b-4c19-946a-da3b809a4ea5',
        'a51d970e-05b3-4a69-9bfb-31d55914ebf2'
      )
  AND v.current_status NOT IN (
        '30a51fe2-7bfc-11ef-8dbd-debc78dc4774',
        'af105f46-b61b-11ef-9cd2-0242ac120002'
      )
  [ONLY_ADD_DATE_FILTER_IF_MENTIONED]
  [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
  AND (t.vehicle_id IS NULL OR t.{docNumberField} IS NULL)";
                }
            }
            else
            {
                if (isListQuery)
                {
                    Console.WriteLine("444444");
                    var docNumberField = GetDocNumberField(targetTable);

                    
                    queryPattern = $@"SELECT 
    v.registration_no AS ""Registration Number"",
    t.{docNumberField} AS ""Document Number"",
    t.start_date AS ""Issue Date"",
    t.end_date AS ""Expiry Date"",
    t.status AS ""Status"",
    COALESCE(vt.value, v.vehicle_type::text) AS ""Vehicle Type"",

FROM {targetTable} t
JOIN vehicle_registration v ON v.id = t.vehicle_id
LEFT JOIN static_general_master vt
  ON v.vehicle_type = vt.id
  {commonFilters}
   /* Dont skip this commonFilters variable in any query*/ 
  AND LOWER(t.status) = 'active'
/* [OPTIONAL: ADD BRANCH FILTER HERE IF USER EXPLICITLY MENTIONS BRANCH] */
ORDER BY t.end_date DESC;";
                }
                else if (isGroupByBranch || hasBranchName || isGroupByDepartment || hasDepartmentName || 
             isGroupByDivision || hasDivisionName || isGroupByCompany || hasCompanyName)
    {
        // Enhanced grouping logic for all organizational levels
        if ((hasBranchName || hasDepartmentName || hasDivisionName || hasCompanyName) && 
            !(isGroupByBranch || isGroupByDepartment || isGroupByDivision || isGroupByCompany))
        {
            // Single entity count (specific branch/department/division/company)
            Console.WriteLine("Single entity count");
            queryPattern = $@"
SELECT COUNT(*) AS ""Active {targetTable.ToUpper()} Count""
FROM {targetTable} t
JOIN vehicle_registration v ON v.id = t.vehicle_id
WHERE LOWER(t.status) = 'active'
    {commonFilters}
    [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
    [ONLY_ADD_DEPARTMENT_FILTER_IF_MENTIONED]
    [ONLY_ADD_DIVISION_FILTER_IF_MENTIONED]
    [ONLY_ADD_COMPANY_FILTER_IF_MENTIONED]";
        }
        else
        {
            // Multi-group analysis - determine which grouping to use
            string groupField, joinTable, joinCondition, groupLabel;
            
            if (isGroupByCompany || hasCompanyName)
            {
                groupField = "mf.name";
                joinTable = "mst_facility mf";
                joinCondition = "v.company = mf.id";
                groupLabel = "Company Name";
            }
            else if (isGroupByDivision || hasDivisionName)
            {
                groupField = "mdv.name";
                joinTable = "mst_division mdv";
                joinCondition = "v.division = mdv.id";
                groupLabel = "Division Name";
            }
            else if (isGroupByDepartment || hasDepartmentName)
            {
                groupField = "md.name";
                joinTable = "mst_departmet md";
                joinCondition = "v.department = md.id";
                groupLabel = "Department Name";
            }
            else // Default to branch
            {
                groupField = "mb.name";
                joinTable = "mst_branch mb";
                joinCondition = "v.branch = mb.id";
                groupLabel = "Branch Name";
            }
            
            Console.WriteLine($"Multi-group analysis: {groupLabel}");
            queryPattern = $@"
SELECT 
    {groupField} AS ""{groupLabel}"",
    COUNT(*) AS ""Active {targetTable.ToUpper()} Count""
FROM {targetTable} t
JOIN vehicle_registration v ON v.id = t.vehicle_id
LEFT JOIN {joinTable} ON {joinCondition}
WHERE LOWER(t.status) = 'active'
    {commonFilters}
    [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
    [ONLY_ADD_DEPARTMENT_FILTER_IF_MENTIONED]
    [ONLY_ADD_DIVISION_FILTER_IF_MENTIONED]
    [ONLY_ADD_COMPANY_FILTER_IF_MENTIONED]
GROUP BY {groupField}
ORDER BY COUNT(*) DESC";
        }
    }
                else
                {

                    if (targetTable.ToLower() == "client_contract")
                    {

                        Console.WriteLine(targetTable);
                        queryPattern = $@"
    SELECT COUNT(*) AS {countColumn}
    FROM {targetTable} t
    WHERE LOWER(t.status) = 'active'
      [ADD TIME FILTER HERE IF USER MENTIONS ANY TIME PERIOD]
    GROUP BY sg_branch.value
    ORDER BY {countColumn} DESC";
                    }
                    else
                        Console.WriteLine("872368");
                    {
                        if (questionLower.Contains("active"))
                        {

                            queryPattern = $@"
    SELECT COUNT(*) AS {countColumn}
    FROM {targetTable} t
    JOIN vehicle_registration v ON v.id = t.vehicle_id
    {commonFilters}
     /* Dont skip this commonFilters variable in any query*/ 
      AND LOWER(t.status) = 'active'
      [ADD TIME FILTER HERE IF USER MENTIONS ANY TIME PERIOD]
    GROUP BY sg_branch.value
    ORDER BY {countColumn} DESC";
                        }
                        else
                        {
                            Console.WriteLine("87868");
                            queryPattern = $@"
SELECT
    (SELECT COUNT(*) FROM {targetTable} t
        JOIN vehicle_registration v ON v.id = t.vehicle_id
        WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5','a51d970e-05b3-4a69-9bfb-31d55914ebf2')
          AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774','af105f46-b61b-11ef-9cd2-0242ac120002')
          AND LOWER(t.status) = 'active') 
    +
    (SELECT COUNT(*) FROM (
        SELECT DISTINCT ON (v.id) t.id
        FROM {targetTable} t
        JOIN vehicle_registration v ON v.id = t.vehicle_id
        WHERE v.rto_status NOT IN ('60b5083f-d17b-4c19-946a-da3b809a4ea5','a51d970e-05b3-4a69-9bfb-31d55914ebf2')
          AND v.current_status NOT IN ('30a51fe2-7bfc-11ef-8dbd-debc78dc4774','af105f46-b61b-11ef-9cd2-0242ac120002')
          AND LOWER(t.status) = 'inactive'
          AND EXISTS (SELECT 1 FROM {targetTable} t2 WHERE t2.vehicle_id = v.id)
          AND NOT EXISTS (SELECT 1 FROM {targetTable} t2 WHERE t2.vehicle_id = v.id AND LOWER(t2.status) <> 'inactive')
          [ONLY_ADD_DATE_FILTER_IF_MENTIONED]
          [ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]
        ORDER BY v.id, t.end_date DESC
    ) sub) AS {countColumn}
    ;";
                        }


                    }
                }
            }
            var prompt = $@" This are my schema context {schemaContext}
You are an expert PostgreSQL query generator. Analyze the user 4444question and generate the EXACT query pattern below.

Current Year: {DateTime.Now.Year}
User Question: {question}
Target Table: {targetTable}
 Query Type: {queryType}

Generate this EXACT query pattern:
{queryPattern} or {queryPatterns} 

Important Update for Aggregation(Supported groupable attributes is Branch, Department, company and  Division name):
- If the user question mentions any attribute in a way that implies grouping or counting per that attribute (e.g., “branch-wise”, “per department”, “for each company”, “across divisions”), generate SQL that:
    1. Groups the results by the relevant attribute
    2. Returns the attribute name with a meaningful column alias and the aggregated count or sum
    3. Orders results by the count descending
    


Time Filter Rules:
- If user mentions time periods, add appropriate date filter
- For renewal queries: Use t.end_date for expiry-based filtering
- For active queries: Use t.start_date
- For pending queries: Use t.start_date for date filtering
- Use PostgreSQL date functions: DATE_TRUNC(), CURRENT_DATE, INTERVAL
- For YEARLY queries, use full year range format:
  * 'current year' (2025) → AND t.end_date >= '2025-01-01' AND t.end_date <= '2025-12-31' (renewal) OR AND t.start_date >= '2025-01-01' AND t.start_date <= '2025-12-31' (active/pending)
  * 'previous year' (2024) → AND t.end_date >= '2024-01-01' AND t.end_date <= '2024-12-31' (renewal) OR AND t.start_date >= '2024-01-01' AND t.start_date <= '2024-12-31' (active/pending)
  * 'in 2023' → AND t.end_date >= '2023-01-01' AND t.end_date <= '2023-12-31' (renewal) OR AND t.start_date >= '2023-01-01' AND t.start_date <= '2023-12-31' (active/pending)
- For other periods:
  * 'current week' → Use t.end_date for renewal, t.start_date for active/pending
  * 'previous week' → Use t.end_date for renewal, t.start_date for active/pending
  * 'last week' → Use t.end_date for renewal, t.start_date for active/pending
  * 'this month' → Use t.end_date for renewal, t.start_date for active/pending
  * 'last month' → Use t.end_date for renewal, t.start_date for active/pending
Branch Filter Rules:
- If user mentions branch names, add branch filter using t.branch (for renewal) or v.branch (for active)
- Use these exact branch IDs:
  * 'Odisha' → AND t.branch = '4ed2f61c-a580-11ef-b864-0242ac120002' (renewal) or AND v.branch = '4ed2f61c-a580-11ef-b864-0242ac120002' (active)
  * 'Assam' → AND t.branch = '4ed2f572-a580-11ef-b864-0242ac120002' (renewal) or AND v.branch = '4ed2f572-a580-11ef-b864-0242ac120002' (active)
  * 'Gujarat' → AND t.branch = '4ed2f496-a580-11ef-b864-0242ac120002' (renewal) or AND v.branch = '4ed2f496-a580-11ef-b864-0242ac120002' (active)
  * 'Arunachal Pradesh' → AND t.branch = '7f485117-862c-4205-bb82-b3454657874e' (renewal) or AND v.branch = '7f485117-862c-4205-bb82-b3454657874e' (active)
  * 'Madhya Pradesh' → AND t.branch = '40a73ab8-7cb2-11ef-b864-0242ac120002' (renewal) or AND v.branch = '40a73ab8-7cb2-11ef-b864-0242ac120002' (active)

IMPORTANT: For yearly queries, use actual year numbers. Current year is 2025, so previous year is 2024.

CRITICAL RULES:
1. ONLY add date filters if user explicitly mentions time periods (year, month, week, etc.)
2. ONLY add branch filters if user explicitly mentions branch names
3. If NO date mentioned - remove entire placeholder line
4. If NO branch mentioned - remove entire placeholder line
5. Do NOT add current year filter automatically
6. Return clean SQL without any placeholder text";





var response = await CallOpenAI(prompt);
Console.WriteLine($"1112222{response}");
// Extract the raw SQL from AI response
var cleaned = CleanSQLResponse(response);

var sqlQuery = ExtractSQLFromResponse(cleaned);
Console.WriteLine($"2222111{sqlQuery}");
// Fix GROUP BY alias to use the SELECT column alias



// Return the fixed SQL
return sqlQuery;
        }

private string CleanSQLResponse(string rawResponse)
{
    if (string.IsNullOrWhiteSpace(rawResponse))
        return rawResponse;

    var cleaned = rawResponse
        .Replace("```json", "", StringComparison.OrdinalIgnoreCase)
        .Replace("```", "", StringComparison.OrdinalIgnoreCase)
        .Trim();

    // Validate JSON
    try
    {
        using var doc = JsonDocument.Parse(cleaned);
        return cleaned;
    }
    catch
    {
        // fallback: try to extract substring between { ... }
        var start = cleaned.IndexOf('{');
        var end = cleaned.LastIndexOf('}');
        if (start >= 0 && end > start)
            return cleaned.Substring(start, end - start + 1);
    }

    return cleaned;
}


        private string GetDocReqField(string tableName)
        {
            return tableName switch
            {
                "puc" => "doc_req_puc",
                "fitness" => "doc_req_fitness",
                "insurance" => "doc_req_insurance",
                "permit" => "doc_req_permit",
                "mvtax" => "doc_req_mvtax",
                "aitp_detail" => "doc_req_aitp",
                "authorization_detail" => "doc_req_authorization",
                _ => "doc_req_puc"
            };
        }
        
        private string GetDocNumberField(string tableName)
        {
            return tableName switch
            {
                "puc" => "puc_no",
                "fitness" => "fitness_no",
                "insurance" => "policy_no",
                "permit" => "permit_no",
                "mvtax" => "mvtax_no",
                "aitp_detail" => "aitp_no",
                "authorization_detail" => "authorization_no",
                _ => "puc_no"
            };
        }
        
        private ConversationContext GetOrCreateContext(string sessionId)
        {
            if (!_conversations.ContainsKey(sessionId))
            {
                _conversations[sessionId] = new ConversationContext();
            }
            return _conversations[sessionId];
        }
        
        private async Task<string> EnhanceQuestionWithContext(string question, ConversationContext context)
        {
            if (context.LastQuery == null || IsStandaloneQuestion(question))
                return question;
                
            // Check if user wants to see details of previous count query
            var lowerQuestion = question.ToLower();
            var isListRequest = lowerQuestion.Contains("list") || lowerQuestion.Contains("show") || 
                               lowerQuestion.Contains("display") || lowerQuestion.Contains("details") ||
                               lowerQuestion.Contains("those") || lowerQuestion.Contains("them") ||
                               lowerQuestion.Contains("these") || lowerQuestion.Contains("which ones");
            
            if (isListRequest && context.LastSqlQuery != null && context.LastSqlQuery.Contains("COUNT(*)"))
            {
                // Convert previous count query to list query
                var listQuery = ConvertCountToListQuery(context.LastSqlQuery, context.LastQueryType);
                if (!string.IsNullOrEmpty(listQuery))
                {
                    // Update context with list query
                    context.LastSqlQuery = listQuery;
                    return context.LastQuery + " show details";
                }
            }
                
            var contextPrompt = $@"Previous query: {context.LastQuery}
Previous SQL: {context.LastSqlQuery}
Current question: {question}

Analyze if the current question is a follow-up that refers to the previous query results.
Look for indicators like: 'those', 'them', 'these', 'list', 'show me', 'display', 'details', 'which ones', 'what are they'.

If it's a follow-up, enhance the question by combining context from the previous query.
For example:
- Previous: 'vehicles with expired insurance'
- Current: 'show me the list'
- Enhanced: 'show me the list of vehicles with expired insurance'

If it's NOT a follow-up, return the original question unchanged.

Enhanced question:";
            
            try
            {
                var response = await CallOpenAI(contextPrompt);
                var enhanced = response.Trim().Replace("Enhanced question:", "").Trim();
                Console.WriteLine($"Context enhancement: '{question}' -> '{enhanced}'");
                return enhanced;
            }
            catch
            {
                return question;
            }
        }
        
        private string ConvertCountToListQuery(string countQuery, string queryType)
        {
            try
            {
                // Convert COUNT(*) to SELECT with appropriate columns
                if (queryType?.Contains("renewal") == true)
                {
                    return countQuery.Replace("SELECT COUNT(*) AS renewalcount", "SELECT DISTINCT ON (v.id) v.registration_no AS \"Registration Number\", t.end_date AS \"Expiry Date\", t.status AS \"Status\"")
                                    .Replace("FROM (", "FROM (")
                                    .Replace(") sub", ") ORDER BY v.registration_no");
                }
                else if (queryType?.Contains("pending") == true)
                {
                    return countQuery.Replace("SELECT COUNT(*) AS pendingcount", "SELECT v.registration_no AS \"Registration Number\", v.vehicle_type AS \"Vehicle Type\", CASE WHEN t.vehicle_id IS NULL THEN 'Missing Document' ELSE 'Incomplete Document' END AS \"Status\"")
                                    .Replace(";", " ORDER BY v.registration_no;");
                }
                else if (queryType?.Contains("active") == true)
                {
                    return countQuery.Replace("SELECT COUNT(*) AS activecount", "SELECT v.registration_no AS \"Registration Number\", t.start_date AS \"Issue Date\", t.end_date AS \"Expiry Date\", t.status AS \"Status\"")
                                    .Replace(";", " ORDER BY t.end_date DESC;");
                }
            }
            catch
            {
                return "";
            }
            return "";
        }
        
        private bool IsStandaloneQuestion(string question)
        {
            var followUpIndicators = new[] { "those", "them", "these", "list", "show me", "display", "details", "which ones", "what are they", "give me", "can you show" };
            var lowerQuestion = question.ToLower();
            return !followUpIndicators.Any(indicator => lowerQuestion.Contains(indicator)) && 
                   !lowerQuestion.StartsWith("show") && 
                   !lowerQuestion.StartsWith("list") && 
                   !lowerQuestion.StartsWith("display");
        }

        private string GetEnhancedSchemaContext()
        {
            return "You are an expert PostgreSQL query generator for the Chartered ERP Vehicle Management System.\n\n" +
                "### CRITICAL: ONLY USE THESE EXACT TABLE NAMES - DO NOT HALLUCINATE:\n" +
                "**EXISTING TABLES ONLY:**\n" +
                "- vehicle_registration\n" +
                "- insurance\n" +
                "- fitness\n" +
                "- permit\n" +
                "- puc\n" +
                "- mvtax\n" +
                "- aitp_detail\n" +
                "- authorization_detail\n" +
                "- static_general_master\n" +
                "- mst_facility\n" +
                "- mst_division\n" +
                "- mst_branch\n" +
                "- mst_departmet\n" +
                "- client_contract\n\n" +
                "**TABLES THAT DO NOT EXIST - NEVER USE:**\n" +
                "- maintenance (does not exist)\n" +
                "- replacement (does not exist)\n" +
                "- vehicle_maintenance (does not exist)\n" +
                "- service_records (does not exist)\n\n" +
                "### ACTUAL DATABASE SCHEMA:\n" +
                "**Main Tables:**\n" +
                "- vehicle_registration: id, registration_no, vehicle_type(uuid→static_general_master), manufacturer(uuid→static_general_master), company(uuid→mst_facility), division(uuid→mst_division), branch(uuid→mst_branch), department(uuid→mst_departmet), registration_date, status\n" +
                "- insurance: id, vehicle_id, policy_no, start_date, end_date, insurance_type(uuid→static_general_master), agent_name(uuid), gross_premium_amount, company, division, branch, department, status\n" +
                "- fitness: id, vehicle_id, fitness_no, start_date, end_date, company, division, branch, department, status\n" +
                "- permit: id, vehicle_id, permit_no, permit_type(uuid→static_general_master), start_date, end_date, company, division, branch, department, status\n" +
                "- puc: id, vehicle_id, puc_no, start_date, end_date, company, division, branch, department, status\n" +
                "- mvtax: id, vehicle_id, mvtax_no, mvtax_type, start_date, end_date, status, receipt_amount, company, division, branch, department\n" +
                "- aitp_detail: id, vehicle_id, aitp_no, start_date, end_date, status, receipt_amount, company, division, branch, department\n" +
                "- authorization_detail: id, vehicle_id, authorization_no, start_date, end_date, status, receipt_amount, company, division, branch, department\n\n" +
                "- client_contract: id, contract_name, contract_no, start_date, end_date, status, receipt_amount, company, division, branch, department\n\n" +
                "**Master Tables:**\n" +
                "- static_general_master: id, value (stores vehicle_type, manufacturer, fuel_type names)\n" +
                "- mst_facility: id, name , latitude, longitude(company names)\n" +
                "- mst_division: id, name (division names)\n" +
                "- mst_branch: id, name (branch names)\n" +
                "- mst_departmet: id, name, latitude, longitude (department names)\n\n" +
                "- district: id, name" +
                "### CRITICAL RULES:\n" +
                "1. ONLY use tables that exist in the schema above\n" +
                "2. NEVER reference maintenance, replacement, or any other non-existent tables\n" +
                "3. Use meaningful column aliases: registration_no AS \"Registration Number\"\n" +
                "4. Keep queries simple and avoid complex JOINs\n" +
                "5. Use tenant_id = '00000000-0000-0000-0000-000000000000' for filtering";
        }
        
        

        private string GetQueryPatterns()
        {

            Console.WriteLine("ME also here ");
            return "### SIMPLE CONTRACT PATTERN:\n" +
                "**For client contracts, use this simple pattern:**\n\n" +
                "```sql\n" +
                "SELECT c.client_name AS \"Client Name\",\n" +
                "       c.contract_no AS \"Contract Number\",\n" +
                "       c.start_date AS \"Start Date\",\n" +
                "       c.end_date AS \"End Date\"\n" +
                "FROM client_contract c\n" +
                "WHERE LOWER(c.status) = 'active'\n" +
                "ORDER BY c.start_date DESC;\n" +
                "```\n\n" +
                "### OTHER QUERY PATTERNS:\n\n" +
                "**Vehicle Search with Names:**\n" +
                "```sql\n" +
                "SELECT vr.registration_no, vt.value AS vehicle_type_name, mfg.value AS manufacturer_name\n" +
                "FROM vehicle_registration vr\n" +
                "LEFT JOIN static_general_master vt ON vr.vehicle_type = vt.id\n" +
                "LEFT JOIN static_general_master mfg ON vr.manufacturer = mfg.id\n" +
                "WHERE vr.registration_no ILIKE '%{term}%'\n" +
                "```\n\n" +
                
                "```";
        }

        private string NormalizeQuestion(string question)
        {
            question = question.ToLower().Trim();
            
            var normalizations = new Dictionary<string, string>
            {
                { "expired fitness", "vehicles with expired fitness certificates" },
                { "expired insurance", "vehicles with expired insurance policies" },
                { "expired puc", "vehicles with expired PUC certificates" },
                { "expired permits", "vehicles with expired permits" },
                { "expired authorization", "vehicles with expired authorization certificates" },
                { "expired aitp", "vehicles with expired AITP certificates" },
                { "expired mv tax", "vehicles with expired MV tax certificates" },
                { "expired mvtax", "vehicles with expired MV tax certificates" },
                { "missing puc", "vehicles that require PUC certificates but don't have them" },
                { "missing insurance", "vehicles that require insurance but don't have active policies" },
                { "expiring soon", "expiring in next 30 days" },
                { "how many vehicles", "count vehicles" },
                { "total vehicles", "count vehicles" },
                { "find vehicle", "search vehicle" },
                { "renewal", "vehicles needing renewal" },
                { "need renewal", "vehicles needing renewal" },
                { "require renewal", "vehicles needing renewal" },
                { "renew", "vehicles needing renewal" },
                { "certificates for renewal", "vehicles needing renewal certificates" },
                { "pending documents", "vehicles with pending documents" },
                { "pending puc", "vehicles with pending PUC documents" },
                { "pending fitness", "vehicles with pending fitness documents" },
                { "pending insurance", "vehicles with pending insurance documents" },
                { "pending permits", "vehicles with pending permit documents" },
                { "pending authorization", "vehicles with pending authorization documents" },
                { "pending aitp", "vehicles with pending AITP documents" },
                { "pending mv tax", "vehicles with pending MV tax documents" },
                { "client contracts", "client contracts with branch and date filters" },
                { "contract count", "client contracts with branch and date filters" },
                { "active contracts", "client contracts with branch and date filters" }
            };
            
            foreach (var norm in normalizations)
            {
                if (question.Contains(norm.Key))
                {
                    question = question.Replace(norm.Key, norm.Value);
                }
            }
            
            return question;
        }
        


        private async Task<string> CallOpenAI(string prompt)
        {
            try
            {
                var apiKey = _config["AzureOpenAI:ApiKey"];
                var endpoint = _config["AzureOpenAI:Endpoint"];
                var deploymentName = _config["AzureOpenAI:DeploymentName"];
                
                Console.WriteLine($"OpenAI Config - Endpoint: {endpoint}, Deployment: {deploymentName}");
                
                if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(endpoint))
                {
                    throw new Exception("Azure OpenAI configuration missing");
                }

                var requestBody = new
                {
                    messages = new[]
                    {
                        new { role = "system", content = "You are an expert PostgreSQL query generator for the Chartered ERP Vehicle Management System. Always return valid JSON with quoted property names. Follow the exact format specified in the prompt." },
                        new { role = "user", content = prompt }
                    },
                    max_tokens = 1000,
                    temperature = 0.1
                };

                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Add("api-key", apiKey);

                var url = $"{endpoint}openai/deployments/{deploymentName}/chat/completions?api-version=2024-02-15-preview";
                Console.WriteLine($"Making request to: {url}");
                
                var response = await _httpClient.PostAsJsonAsync(url, requestBody);
                var responseContent = await response.Content.ReadAsStringAsync();
                
                Console.WriteLine($"OpenAI Response Status: {response.StatusCode}");
                Console.WriteLine($"OpenAI Response: {responseContent}");

                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"OpenAI API error ({response.StatusCode}): {responseContent}");
                }

                var jsonResponse = JsonDocument.Parse(responseContent);
                var sqlQuery = jsonResponse.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString()?.Trim();

                Console.WriteLine($"Generated SQL before cleaning: {sqlQuery}");
                var cleanedQuery = sqlQuery;
                Console.WriteLine($"Cleaned SQL: {cleanedQuery}");
                
                return cleanedQuery;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"OpenAI API Error: {ex.Message}");
                throw new Exception($"Failed to generate SQL query: {ex.Message}");
            }
        }

        private string ExtractSQLFromResponse(string response)
        {
            try
            {
                // Try to parse as JSON first
                var jsonDoc = JsonDocument.Parse(response);
                
                // Check for "sql" property
                if (jsonDoc.RootElement.TryGetProperty("sql", out var sqlProp))
                {
                    var sqlContent = sqlProp.GetString()?.Trim() ?? "";
                    
                    // Check if it's an error message or comment
                    if (sqlContent.StartsWith("--") || sqlContent.ToLower().Contains("error") || sqlContent.ToLower().Contains("no valid query"))
                    {
                        return ""; // Return empty to trigger fallback
                    }
                    
                    return sqlContent;
                }
                
                // Check for "query" property
                if (jsonDoc.RootElement.TryGetProperty("query", out var queryProp))
                {
                    return queryProp.GetString()?.Trim() ?? "";
                }
                
                // Check for "queries" array
                if (jsonDoc.RootElement.TryGetProperty("queries", out var queries) && queries.GetArrayLength() > 0)
                {
                    return queries[0].GetProperty("sql").GetString()?.Trim() ?? "";
                }
            }
            catch
            {
                // JSON parsing failed, try to extract SQL from text
            }
            
            // If JSON parsing fails, try to extract SQL from text
            var lines = response.Split('\n');
            var sqlLines = new List<string>();
            bool inSqlBlock = false;
            
            foreach (var line in lines)
            {
                if (line.Trim().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                {
                    inSqlBlock = true;
                }
                
                if (inSqlBlock)
                {
                    sqlLines.Add(line);
                    if (line.Trim().EndsWith(";"))
                    {
                        break;
                    }
                }
            }
            
            var extractedSQL = sqlLines.Count > 0 ? string.Join("\n", sqlLines) : "";
            
            // If no valid SQL found, return empty string to trigger fallback
            if (string.IsNullOrEmpty(extractedSQL) || extractedSQL.StartsWith("--") || extractedSQL.ToLower().Contains("error"))
            {
                return "";
            }
            
            return extractedSQL;
        }

        private async Task<string> GenerateAIOverview(string question, object data, string language = "en")
        {
            var results = ConvertToDict(data);
            
            if (!results.Any())
            {
                return GenerateNoDataResponse(question, language);
            }
            
            // Extract the actual count value from SQL result
            var actualCount = ExtractCountFromResults(results);
            var insights = AnalyzeDataInsights(results, question);
            
            var languageInstruction = GetLanguageInstruction(language);
            
            var prompt = $@"You are a fleet management analyst. Based on the query results, provide a direct response.

{languageInstruction}

User Question: {question}
Actual Count: {actualCount}
Data Analysis: {insights}

Provide a direct response that:

2. **Do not infer, guess, estimate, or assume** any number or trend not explicitly visible for List, Show and Display.
3. Must be written in natural language sentences (no bullet points, no JSON, no lists).
4. MUST be concise
5. Do NOT include advice, recommendations, or action steps
6. ONLY factual distribution insights
7. CRITICAL: Every single word MUST be in the specified language - no mixing allowed
8. DO NOT use any prefixes like Summary, Answer, Response, Overview
9. Start directly with the main information
10.  Always reference Total Count from the dataset and not assume 0 if a column is missing.

Direct response:";

            try
            {
                var response = await CallOpenAI(prompt);
                return CleanAIResponse(response);
            }
            catch
            {
                return GenerateFallbackSummary(question, actualCount, results, language);
            }
        }
        
        private int ExtractCountFromResults(List<Dictionary<string, object>> results)
        {
            if (!results.Any()) return 0;

            // Collect all possible numeric values from columns containing "count"
            var counts = new List<int>();

            foreach (var row in results)
            {
                var countKey = row.Keys.FirstOrDefault(k => k.ToLower().Contains("count"));
                if (countKey != null && row[countKey] != null && int.TryParse(row[countKey].ToString(), out var countVal))
                {
                    counts.Add(countVal);
                }
            }

            if (counts.Any())
            {
                // If multiple rows, sum them up; otherwise return single
                return counts.Sum();
            }

            // Fallback: check for common numeric column names
            var numericColumns = new[] { "total", "sum", "number", "qty", "quantity" };
            foreach (var colName in numericColumns)
            {
                var keyMatches = results.SelectMany(r => r.Keys.Where(k => k.Equals(colName, StringComparison.OrdinalIgnoreCase)))
                                        .Distinct()
                                        .ToList();

                if (keyMatches.Any())
                {
                    var total = results.Sum(r =>
                    {
                        if (int.TryParse(r[keyMatches.First()]?.ToString(), out var val)) return val;
                        return 0;
                    });
                    return total;
                }
            }

            // Fallback: if only one numeric column exists across rows, sum it
            var allNumericKeys = results.First().Keys
                .Where(k => results.All(r => r[k] != null && int.TryParse(r[k].ToString(), out _)))
                .ToList();

            if (allNumericKeys.Count == 1)
            {
                var key = allNumericKeys.First();
                return results.Sum(r => int.Parse(r[key].ToString()));
            }

            // Last fallback: return row count
            return results.Count;
        }

        
        // private int ExtractCountFromResults(List<Dictionary<string, object>> results)
        // {
        //     if (results == null || !results.Any())
        //         return 0;

        //     var counts = new List<int>();

        //     foreach (var row in results)
        //     {
        //         if (row == null || !row.Any()) continue;

        //         // Step 1: Look for any column containing "count" in its name
        //         var countKey = row.Keys.FirstOrDefault(k => k.ToLower().Contains("count"));
        //         if (countKey != null && row[countKey] != null)
        //         {
        //             if (int.TryParse(row[countKey].ToString(), out var c))
        //             {
        //                 counts.Add(c);
        //                 continue; // move to next row
        //             }
        //         }

        //         // Step 2: Look for common numeric columns
        //         var numericColumns = new[] { "total", "sum", "number", "qty", "quantity" };
        //         foreach (var colName in numericColumns)
        //         {
        //             var key = row.Keys.FirstOrDefault(k => k.ToLower() == colName.ToLower());
        //             if (key != null && row[key] != null)
        //             {
        //                 if (int.TryParse(row[key].ToString(), out var c))
        //                 {
        //                     counts.Add(c);
        //                 }
        //             }
        //         }

        //         // Step 3 (optional): fallback to any numeric column
        //         foreach (var key in row.Keys)
        //         {
        //             if (row[key] != null && int.TryParse(row[key].ToString(), out var c))
        //             {
        //                 counts.Add(c);
        //             }
        //         }
        //     }

        //     // Return the sum of all counts across all rows
        //     return counts.Any() ? counts.Sum() : 0;
        // }



        
        private string GetLanguageInstruction(string language)
        {
            return language switch
            {
                "hi" => "CRITICAL REQUIREMENT: You MUST respond COMPLETELY in Hindi (हिंदी) language only. Do NOT use ANY English words whatsoever. Do NOT use prefixes like Summary, Answer, Response. Start directly with the main content. Translate ALL technical terms, numbers, and concepts to proper Hindi. Every single word must be in Hindi script.",
                "gu" => "CRITICAL REQUIREMENT: You MUST respond COMPLETELY in Gujarati (ગુજરાતી) language only. Do NOT use ANY English words whatsoever. Do NOT use prefixes like Summary, Answer, Response. Start directly with the main content. Translate ALL technical terms, numbers, and concepts to proper Gujarati. Every single word must be in Gujarati script.",
                _ => "IMPORTANT: You MUST respond ONLY in English. Use clear, professional English. Do NOT use prefixes like Summary, Answer, Response. Start directly with the main content."
            };
        }
        
        private string GetNoQueryResponse(string language)
        {
            return language switch
            {
                "hi" => "मैं आपके प्रश्न के लिए SQL क्वेरी नहीं बना सका। अनुरोधित जानकारी हमारे डेटाबेस स्कीमा में उपलब्ध नहीं हो सकती है। कृपया अपना प्रश्न दोबारा लिखें या वाहन, बीमा, परमिट, फिटनेस प्रमाणपत्र, या PUC प्रमाणपत्र के बारे में पूछें।",
                "gu" => "હું તમારા પ્રશ્ન માટે SQL ક્વેરી બનાવી શક્યો નથી. વિનંતી કરેલી માહિતી અમારા ડેટાબેસ સ્કીમામાં ઉપલબ્ધ ન હોઈ શકે. કૃપયા તમારો પ્રશ્ન ફરીથી લખો અથવા વાહન, વીમો, પરમિટ, ફિટનેસ પ્રમાણપત્ર, અથવા PUC પ્રમાણપત્ર વિશે પૂછો.",
                _ => "I couldn't generate a SQL query for your question. The requested information may not be available in our database schema. Please try rephrasing your question or ask about vehicles, insurance, permits, fitness certificates, or PUC certificates."
            };
        }
        
        private string GenerateNoDataResponse(string question, string language = "en")
        {
            var lowerQuestion = question.ToLower();
            
            if (language == "hi")
            {
                if (lowerQuestion.Contains("expired"))
                    return "बहुत अच्छी खबर! आपके मानदंडों से मेल खाने वाले कोई समाप्त दस्तावेज़ नहीं मिले। सभी संबंधित प्रमाणपत्र वर्तमान प्रतीत होते हैं।";
                if (lowerQuestion.Contains("missing") || lowerQuestion.Contains("pending"))
                    return "उत्कृष्ट! कोई लापता या लंबित दस्तावेज़ नहीं मिले। आपकी अनुपालन स्थिति अच्छी लग रही है।";
                if (lowerQuestion.Contains("renewal"))
                    return "वर्तमान में कोई वाहन निर्दिष्ट दस्तावेजों के लिए नवीनीकरण की आवश्यकता नहीं है। आपका बेड़ा अनुपालन अद्यतित है।";
                return "आपके क्वेरी मानदंडों से मेल खाने वाले कोई रिकॉर्ड नहीं मिले। यह अच्छे अनुपालन का संकेत हो सकता है या आप अपने खोज पैरामीटर समायोजित करना चाह सकते हैं।";
            }
            
            if (language == "gu")
            {
                if (lowerQuestion.Contains("expired"))
                    return "ખૂબ સારા સમાચાર! તમારા માપદંડો સાથે મેળ ખાતા કોઈ સમાપ્ત દસ્તાવેજો મળ્યા નથી. બધા સંબંધિત પ્રમાણપત્રો વર્તમાન લાગે છે.";
                if (lowerQuestion.Contains("missing") || lowerQuestion.Contains("pending"))
                    return "ઉત્કૃષ્ટ! કોઈ ગુમ અથવા બાકી દસ્તાવેજો મળ્યા નથી. તમારી અનુપાલન સ્થિતિ સારી લાગે છે.";
                if (lowerQuestion.Contains("renewal"))
                    return "હાલમાં કોઈ વાહનોને નિર્દિષ્ટ દસ્તાવેજો માટે નવીનીકરણની જરૂર નથી. તમારા વાહનોનું અનુપાલન અપડેટ છે.";
                return "તમારા ક્વેરી માપદંડો સાથે મેળ ખાતા કોઈ રેકોર્ડ મળ્યા નથી. આ સારા અનુપાલનનો સંકેત હોઈ શકે છે અથવા તમે તમારા શોધ પેરામીટર સમાયોજિત કરવા માગો છો.";
            }
            
            if (lowerQuestion.Contains("expired"))
                return "Great news! No expired documents found matching your criteria. All relevant certificates appear to be current.";
            if (lowerQuestion.Contains("missing") || lowerQuestion.Contains("pending"))
                return "Excellent! No missing or pending documents found. Your compliance status looks good.";
            if (lowerQuestion.Contains("renewal"))
                return "No vehicles currently require renewal for the specified documents. Your fleet compliance is up to date.";
                
            return "No records found matching your query criteria. This could indicate good compliance or you may want to adjust your search parameters.";
        }
        
        private string AnalyzeDataInsights(List<Dictionary<string, object>> results, string question)
        {
            var insights = new List<string>();
            var lowerQuestion = question.ToLower();

            if (!results.Any()) return "Standard data distribution";

            // ---------------- Date-related patterns ----------------
            var dateColumns = results.First().Keys
                .Where(k => k.ToLower().Contains("date") || k.ToLower().Contains("end_date") || k.ToLower().Contains("start_date"))
                .ToList();

            foreach (var dateCol in dateColumns)
            {
                var dates = results.Where(r => r.ContainsKey(dateCol) && r[dateCol] != null)
                                .Select(r => DateTime.TryParse(r[dateCol].ToString(), out var d) ? d : (DateTime?)null)
                                .Where(d => d.HasValue)
                                .Select(d => d.Value)
                                .ToList();

                if (dates.Any())
                {
                    var expiredCount = dates.Count(d => d < DateTime.Now);
                    var expiringSoon = dates.Count(d => d >= DateTime.Now && d <= DateTime.Now.AddDays(30));

                    if (expiredCount > 0) insights.Add($"{expiredCount} expired items");
                    if (expiringSoon > 0) insights.Add($"{expiringSoon} expiring within 30 days");
                }
            }

            // ---------------- Amount-related patterns ----------------
            var amountColumns = results.First().Keys
                .Where(k => k.ToLower().Contains("amount") || k.ToLower().Contains("premium") || k.ToLower().Contains("cost"))
                .ToList();

            foreach (var amountCol in amountColumns)
            {
                var amounts = results.Where(r => r.ContainsKey(amountCol) && r[amountCol] != null)
                                .Select(r => decimal.TryParse(r[amountCol].ToString(), out var a) ? a : (decimal?)null)
                                .Where(a => a.HasValue)
                                .Select(a => a.Value)
                                .ToList();

                if (amounts.Any())
                {
                    var total = amounts.Sum();
                    var average = amounts.Average();
                    var max = amounts.Max();

                    insights.Add($"Total value: ₹{total:N0}, Average: ₹{average:N0}, Highest: ₹{max:N0}");
                }
            }

            // ---------------- Categorical patterns ----------------
            var statusColumns = results.First().Keys
                .Where(k => k.ToLower().Contains("status") || k.ToLower().Contains("type"))
                .ToList();

            foreach (var statusCol in statusColumns)
            {
                var statusCounts = results.Where(r => r.ContainsKey(statusCol) && r[statusCol] != null)
                                        .GroupBy(r => r[statusCol].ToString())
                                        .ToDictionary(g => g.Key, g => g.Count());

                if (statusCounts.Any())
                {
                    var topStatus = statusCounts.OrderByDescending(kvp => kvp.Value).First();
                    insights.Add($"Most common {statusCol}: {topStatus.Key} ({topStatus.Value} records)");
                }
            }

            // ---------------- Group-wise patterns (branch/division/company/department) ----------------
            var groupKey = results.First().Keys
                .FirstOrDefault(k => k.ToLower().Contains("branch") || k.ToLower().Contains("division") || k.ToLower().Contains("company") || k.ToLower().Contains("vehicle"));

            var countKey = results.First().Keys.FirstOrDefault(k => k.ToLower().Contains("count"));

            if (groupKey != null && countKey != null)
            {
                var groups = results
                    .Where(r => r[groupKey] != null && r[countKey] != null)
                    .Select(r => new
                    {
                        Name = r[groupKey].ToString(),
                        Count = int.TryParse(r[countKey].ToString(), out var c) ? c : 0
                    })
                    .OrderByDescending(x => x.Count)
                    .ToList();

                if (groups.Any())
                {
                    // Generate a concise string with all groups in descending order
                    var groupSummary = string.Join(", ", groups.Select(g => $"{g.Name} ({g.Count})"));
                    insights.Add($"{groupKey} distribution: {groupSummary}");
                }
            }

            return insights.Any() ? string.Join("; ", insights) : "Standard data distribution";
        }



        
        private string PrepareDataPreview(List<Dictionary<string, object>> results, int maxRows)
        {
            var preview = results.Take(maxRows).Select(row => 
            {
                var cleanRow = new Dictionary<string, object>();
                foreach (var kvp in row.Take(5)) // Limit columns too
                {
                    cleanRow[kvp.Key] = kvp.Value?.ToString() ?? "null";
                }
                return cleanRow;
            }).ToList();
            
            return JsonSerializer.Serialize(preview, new JsonSerializerOptions { WriteIndented = false });
        }
        
        private string CleanAIResponse(string response)
        {
            var cleaned = response.Trim()
                          .Trim('{', '}')
                          .Replace("\"Overview\":", "")
                          .Replace("\"Response\":", "")
                          .Replace("\"Summary\":", "")
                          .Replace("\"Answer\":", "")
                          .Replace("\"", "")
                          .Replace("सारांश:", "")
                          .Replace("उत्तर:", "")
                          .Replace("જવાબ:", "")
                          .Replace("સારાંશ:", "")
                          .Trim();
            
            // Remove any line starting with summary/answer prefixes (case insensitive)
            var lines = cleaned.Split('\n');
            var filteredLines = lines.Where(line => 
                !line.Trim().StartsWith("Summary:", StringComparison.OrdinalIgnoreCase) &&
                !line.Trim().StartsWith("Response:", StringComparison.OrdinalIgnoreCase) &&
                !line.Trim().StartsWith("Answer:", StringComparison.OrdinalIgnoreCase) &&
                !line.Trim().StartsWith("AI Overview:", StringComparison.OrdinalIgnoreCase) &&
                !line.Trim().StartsWith("Overview:", StringComparison.OrdinalIgnoreCase)
            ).ToArray();
            
            return string.Join("\n", filteredLines).Trim();
        }
        
        private string GenerateFallbackSummary(string question, int count, List<Dictionary<string, object>> results, string language = "en")
        {
            var lowerQuestion = question.ToLower();
            var insights = ExtractKeyInsights(results);
            
            if (language == "hi")
            {
                if (lowerQuestion.Contains("active") && lowerQuestion.Contains("puc"))
                    return $"आपके बेड़े में वर्तमान में {count} सक्रिय PUC प्रमाणपत्र हैं। {insights} यह इन वाहनों के लिए अच्छे प्रदूषण नियंत्रण अनुपालन को दर्शाता है।";
                if (lowerQuestion.Contains("active") && lowerQuestion.Contains("insurance"))
                    return $"आपके बेड़े में {count} सक्रिय बीमा पॉलिसियाँ हैं। {insights} यह इन वाहनों के लिए अच्छे कवरेज को दर्शाता है।";
                if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                    return $"{count} वाहनों की बीमा पॉलिसियाँ समाप्त हो गई हैं जिन्हें तुरंत नवीनीकरण की आवश्यकता है। {insights} कवरेज बहाल होने तक इन वाहनों का संचालन नहीं करना चाहिए।";
                return $"मैंने आपके प्रश्न से मेल खाने वाले {count} रिकॉर्ड पाए। {insights} विस्तृत विश्लेषण के लिए पूरा डेटा तालिका में प्रदर्शित है।";
            }
            
            if (language == "gu")
            {
                if (lowerQuestion.Contains("active") && lowerQuestion.Contains("puc"))
                    return $"તમારા વાહનોમાં હાલમાં {count} સક્રિય PUC પ્રમાણપત્રો છે. {insights} આ વાહનો માટે સારા પ્રદૂષણ નિયંત્રણ અનુપાલન દર્શાવે છે.";
                if (lowerQuestion.Contains("active") && lowerQuestion.Contains("insurance"))
                    return $"તમારા વાહનોમાં {count} સક્રિય વીમા પોલિસીઓ છે. {insights} આ વાહનો માટે સારું કવરેજ દર્શાવે છે.";
                if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                    return $"{count} વાહનોની વીમા પોલિસીઓ સમાપ્ત થઈ ગઈ છે જેને તાત્કાલિક નવીનીકરણની જરૂર છે. {insights} કવરેજ પુનાસ્થાપિત ન થાય ત્યાં સુધી આ વાહનોનો ઉપયોગ ન કરવો જોઈએ.";
                return $"મેં તમારા પ્રશ્ન સાથે મેળ ખાતા {count} રેકોર્ડ મળ્યા. {insights} વિસ્તૃત વિશ્લેષણ માટે સંપૂર્ણ ડેટા ટેબલમાં પ્રદર્શિત છે.";
            }
            
            if (lowerQuestion.Contains("active") && lowerQuestion.Contains("puc"))
                return $"Your fleet currently has {count} active PUC certificates. {insights} This indicates good pollution control compliance for these vehicles.";
            if (lowerQuestion.Contains("active") && lowerQuestion.Contains("insurance"))
                return $"There are {count} active insurance policies in your fleet. {insights} This shows good coverage for these vehicles.";
            if (lowerQuestion.Contains("active") && lowerQuestion.Contains("fitness"))
                return $"Your fleet has {count} active fitness certificates. {insights} These vehicles are legally compliant for road operations.";
            if (lowerQuestion.Contains("expiring") && lowerQuestion.Contains("insurance"))
                return $"I found {count} insurance policies expiring in the next 30 days. {insights} This requires immediate attention to avoid coverage gaps.";
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                return $"There are {count} vehicles with expired insurance policies that need immediate renewal. {insights} These vehicles should not be operated until coverage is restored.";
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("fitness"))
                return $"I've identified {count} vehicles with expired fitness certificates. {insights} These vehicles cannot legally operate on roads until renewed.";
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("puc"))
                return $"Found {count} vehicles with expired PUC certificates. {insights} Renewal is mandatory for environmental compliance.";
            if (lowerQuestion.Contains("active") && lowerQuestion.Contains("vehicle"))
                return $"Your fleet has {count} active vehicles currently registered and operational. {insights}";
            if (lowerQuestion.Contains("count") || lowerQuestion.Contains("total"))
                return $"The query returned {count} records. {insights} All details are available in the table below for your review.";
                
            return $"I found {count} records matching your query. {insights} The complete data is displayed in the table for detailed analysis.";
        }
        
        private string ExtractKeyInsights(List<Dictionary<string, object>> results)
        {
            if (!results.Any()) return "";
            
            // Look for vehicle type patterns
            var vehicleTypeColumn = results.FirstOrDefault()?.Keys.FirstOrDefault(k => 
                k.ToLower().Contains("vehicle_type") || k.ToLower().Contains("type"));
                
            if (vehicleTypeColumn != null)
            {
                var typeCounts = results.Where(r => r.ContainsKey(vehicleTypeColumn) && r[vehicleTypeColumn] != null)
                                       .GroupBy(r => r[vehicleTypeColumn].ToString())
                                       .ToDictionary(g => g.Key, g => g.Count());
                                       
                if (typeCounts.Any())
                {
                    var topType = typeCounts.OrderByDescending(kvp => kvp.Value).First();
                    return $"Most affected vehicle type is '{topType.Key}' with {topType.Value} vehicles.";
                }
            }
            
            // Look for branch patterns
            var branchColumn = results.FirstOrDefault()?.Keys.FirstOrDefault(k => 
                k.ToLower().Contains("branch") || k.ToLower().Contains("location"));
                
            if (branchColumn != null)
            {
                var branchCounts = results.Where(r => r.ContainsKey(branchColumn) && r[branchColumn] != null)
                                         .GroupBy(r => r[branchColumn].ToString())
                                         .ToDictionary(g => g.Key, g => g.Count());
                                         
                if (branchCounts.Any() && branchCounts.Count > 1)
                {
                    var topBranch = branchCounts.OrderByDescending(kvp => kvp.Value).First();
                    return $"The {topBranch.Key} branch has the highest count with {topBranch.Value} cases.";
                }
            }
            
            return "";
        }

        private async Task<string[]> GenerateFollowUpQuestions(string originalQuestion, object data, string language = "en")
        {
            var results = ConvertToDict(data);
            var resultCount = results.Count;
            
            // Generate contextual questions based on data analysis
            var contextualQuestions = GenerateContextualQuestions(originalQuestion, results, language);
            if (contextualQuestions.Length >= 4)
            {
                return contextualQuestions.Take(4).ToArray();
            }
            
            // Fallback to AI generation with enhanced context
            var dataInsights = AnalyzeDataForQuestions(results);
            var dataPreview = results.Take(2).Select(r => 
                string.Join(", ", r.Take(4).Select(kvp => $"{kvp.Key}: {kvp.Value}"))
            ).ToList();
            
            var languageInstruction = GetLanguageInstruction(language);
            
            var prompt = $@"You are an ERP business analyst. Generate exactly 4 intelligent follow-up questions for vehicle fleet management.

{languageInstruction}

Original Query: {originalQuestion}
Results Found: {resultCount} records
Data Insights: {dataInsights}
Sample Records: {string.Join("; ", dataPreview)}

Generate 4 actionable follow-up questions that:
1. Build upon the current query results
2. Focus on business-critical areas (compliance, costs, renewals, risks)
3. Are specific and actionable for fleet managers
4. Cover different aspects (operational, financial, compliance, planning)
5. CRITICAL: Every word MUST be in the specified language - no English mixing
6. DO NOT use any prefixes or labels
7. Return only the direct questions, one per line

Questions:";

            try
            {
                var response = await CallOpenAI(prompt);
                var questions = response.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                                      .Take(4)
                                      .Select(q => CleanQuestion(q))
                                      .Where(q => q.Length > 15 && q.Contains("?"))
                                      .ToArray();
                                      
                return questions.Length >= 3 ? questions : GetSmartDefaultQuestions(originalQuestion, results, language);
            }
            catch
            {
                return GetSmartDefaultQuestions(originalQuestion, results, language);
            }
        }
        
        private string[] GenerateContextualQuestions(string originalQuestion, List<Dictionary<string, object>> results, string language = "en")
        {
            var questions = new List<string>();
            var lowerQuestion = originalQuestion.ToLower();
            
            if (language == "hi")
            {
                if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                {
                    questions.AddRange(new[]
                    {
                        "मुझे सभी वाहन दिखाएं जिनके फिटनेस प्रमाणपत्र समाप्त हो गए हैं उनके पंजीकरण नंबर के साथ",
                        "गिनती करें कि कितने वाहनों के PUC प्रमाणपत्र समाप्त हो गए हैं शाखा के अनुसार व्यवस्थित",
                        "सभी वाहनों की सूची उनकी शाखा के अनुसार पंजीकरण नंबर और वाहन प्रकार के साथ",
                        "बीमा पॉलिसियाँ दिखाएं जो अगले 30 दिनों में समाप्त होने वाली हैं पॉलिसी विवरण के साथ"
                    });
                }
                else
                {
                    questions.AddRange(new[]
                    {
                        "वाहनों की कुल संख्या उनके प्रकार के अनुसार दिखाएं जैसे वाणिज्यिक, निजी, सरकारी",
                        "सभी वाहन शाखा के अनुसार उनकी वर्तमान स्थिति के साथ दिखाएं",
                        "वाहनों की सूची जिनके दस्तावेज़ अगले 60 दिनों में समाप्त होने वाले हैं",
                        "सक्रिय बीमा पॉलिसियों की कुल संख्या उनके कवरेज विवरण के साथ"
                    });
                }
            }
            else if (language == "gu")
            {
                if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                {
                    questions.AddRange(new[]
                    {
                        "મને બધા વાહનો દર્શાવો જેના ફિટનેસ પ્રમાણપત્ર સમાપ્ત થઈ ગયા છે તેમના નોંધણી નંબર સાથે",
                        "ગણતરી કરો કે કેટલા વાહનોના PUC પ્રમાણપત્ર સમાપ્ત થઈ ગયા છે શાખા સ્થાન મુજબ વ્યવસ્થિત",
                        "બધા વાહનોની યાદી તેમની શાખા મુજબ નોંધણી નંબર અને વાહન પ્રકાર સાથે",
                        "વીમા પોલિસીઓ દર્શાવો જે આગામના 30 દિવસમાં સમાપ્ત થવાની છે પોલિસી વિગતો સાથે"
                    });
                }
                else
                {
                    questions.AddRange(new[]
                    {
                        "વાહનોની કુલ સંખ્યા તેમનா પ્રકાર મુજબ દર્શાવો જેવા કે વાણિજ્યિક, પ્રાઇવેટ, સરકારી",
                        "બધા વાહનો શાખા સ્થાન મુજબ તેમની વર્તમાન સ્થિતિ સાથે દર્શાવો",
                        "વાહનોની યાદી જેના દસ્તાવેજો આગામના 60 દિવસમાં સમાપ્ત થવાના છે",
                        "સક્રિય વીમા પોલિસીઓની કુલ સંખ્યા તેમનா કવરેજ વિગતો સાથે"
                    });
                }
            }
            else
            {
                // English questions (existing logic)
                if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                {
                    questions.AddRange(new[]
                    {
                        "Show me all vehicles that have expired fitness certificates with their registration numbers",
                        "Count how many vehicles have expired PUC certificates organized by branch location",
                        "List all vehicles grouped by their branch with registration numbers and vehicle types",
                        "Show insurance policies that are expiring in the next 30 days with policy details"
                    });
                }
                else if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("fitness"))
                {
                    questions.AddRange(new[]
                    {
                        "Show me all vehicles that have expired insurance policies with policy numbers and dates",
                        "Count how many vehicles have expired PUC certificates grouped by vehicle type",
                        "List all vehicles organized by their type like bus, car, truck with registration details",
                        "Show fitness certificates that are expiring in the next 30 days with vehicle information"
                    });
                }
                else if (lowerQuestion.Contains("active") && lowerQuestion.Contains("vehicle"))
                {
                    questions.AddRange(new[]
                    {
                        "Count total number of vehicles grouped by their type like commercial, private, government",
                        "Show all vehicles organized by branch location with their current status",
                        "List vehicles that have documents expiring in next 60 days with expiry dates",
                        "Count total number of active insurance policies with their coverage details"
                    });
                }
                else if (lowerQuestion.Contains("renewal"))
                {
                    questions.AddRange(new[]
                    {
                        "Show me all vehicles that have any expired certificates like insurance, fitness, or PUC",
                        "Count active vehicles organized by branch with their operational status",
                        "List insurance policies that are expiring soon with renewal deadlines",
                        "Show vehicles that specifically need fitness certificate renewal with current status"
                    });
                }
                else if (lowerQuestion.Contains("count") || lowerQuestion.Contains("total"))
                {
                    questions.AddRange(new[]
                    {
                        "Show all vehicles organized by their type with detailed specifications",
                        "List vehicles grouped by branch location with their assigned departments",
                        "Count how many documents are expired across all vehicle categories",
                        "Show vehicles that have pending renewals with priority based on expiry dates"
                    });
                }
            }
            
            return questions.Take(4).ToArray();
        }
        
        private string AnalyzeDataForQuestions(List<Dictionary<string, object>> results)
        {
            if (!results.Any()) return "No data available";
            
            var insights = new List<string>();
            var firstRow = results.First();
            
            // Check for date columns
            var dateColumns = firstRow.Keys.Where(k => k.ToLower().Contains("date")).Count();
            if (dateColumns > 0) insights.Add("Contains date information");
            
            // Check for amount columns
            var amountColumns = firstRow.Keys.Where(k => 
                k.ToLower().Contains("amount") || k.ToLower().Contains("premium") || k.ToLower().Contains("cost")
            ).Count();
            if (amountColumns > 0) insights.Add("Contains financial data");
            
            // Check for vehicle identifiers
            var vehicleColumns = firstRow.Keys.Where(k => 
                k.ToLower().Contains("registration") || k.ToLower().Contains("vehicle")
            ).Count();
            if (vehicleColumns > 0) insights.Add("Contains vehicle identifiers");
            
            // Check for status information
            var statusColumns = firstRow.Keys.Where(k => k.ToLower().Contains("status")).Count();
            if (statusColumns > 0) insights.Add("Contains status information");
            
            return insights.Any() ? string.Join(", ", insights) : "General data structure";
        }
        
        private string CleanQuestion(string question)
        {
            return question.Trim()
                          .TrimStart('-', '*', '1', '2', '3', '4', '5', '6', '7', '8', '9', '0', '.', ' ', '\t')
                          .Replace('"', ' ')
                          .Replace("  ", " ")
                          .Trim()
                          .Replace("?", "?") // Ensure question mark
                          .Trim();
        }
        
        private string[] GetSmartDefaultQuestions(string originalQuestion, List<Dictionary<string, object>> results, string language = "en")
        {
            var lowerQuestion = originalQuestion.ToLower();
            
            if (language == "hi")
            {
                if (lowerQuestion.Contains("expired"))
                {
                    return new[]
                    {
                        "सभी समाप्त दस्तावेज़ों के नवीनीकरण की कुल लागत का प्रभाव क्या है?",
                        "कौन से समाप्त आइटम सबसे अधिक अनुपालन जोखिम पैदा करते हैं?",
                        "मुझे समाप्ति तिथि और महत्व के आधार पर नवीनीकरण प्राथमिकता मैट्रिक्स दिखाएं",
                        "कौन से विभाग या शाखाओं में सबसे अधिक समाप्त दस्तावेज़ हैं?"
                    };
                }
                return new[]
                {
                    "मुझे कई अनुपालन समस्याओं वाले वाहन दिखाएं जिन्हें तत्काल ध्यान की आवश्यकता है",
                    "अगले 90 दिनों के लिए आगामी नवीनीकरण समयसीमा क्या है?",
                    "बेड़ा रखरखाव और अनुपालन के लिए लागत विश्लेषण रिपोर्ट तैयार करें",
                    "कौन सी वाहन श्रेणियों में सबसे अधिक परिचालन जोखिम है?"
                };
            }
            
            if (language == "gu")
            {
                if (lowerQuestion.Contains("expired"))
                {
                    return new[]
                    {
                        "બધા સમાપ્ત દસ્તાવેજોના નવીનીકરણની કુલ ખર્ચની અસર શું છે?",
                        "કોન સમાપ્ત આઇટમો સેથી વધુ અનુપાલન જોખમ ઉત્પન્ન થાય છે?",
                        "મને સમાપ્તિ તારીખ અને મહત્વનா આધારે નવીનીકરણ પ્રાથમિકતા મેટ્રિક્સ દર્શાવો",
                        "કોન વિભાગ અથવા શાખાઓમાં સેથી વધુ સમાપ્ત દસ્તાવેજો છે?"
                    };
                }
                return new[]
                {
                    "મને અનેક અનુપાલન સમસ્યાઓ વાળા વાહનો દર્શાવો જેને તાત્કાલિક ધ્યાનની જરૂર છે",
                    "આગામના 90 દિવસ માટે આગામી નવીનીકરણ સમયસીમા શું છે?",
                    "વાહનોનா રખરખાવ અને અનુપાલન માટે ખર્ચ વિશ્લેષણ રિપોર્ટ તૈયાર કરો",
                    "કોન વાહન શ્રેણીઓમાં સેથી વધુ ઓપરેશનલ રિસ્ક એક્સપોઝર છે?"
                };
            }
            
            // Smart defaults based on query context (English)
            if (lowerQuestion.Contains("expired"))
            {
                return new[]
                {
                    "What is the total cost impact of renewing all expired documents?",
                    "Which expired items pose the highest compliance risk?",
                    "Show me a renewal priority matrix based on expiry dates and importance",
                    "Which departments or branches have the most expired documents?"
                };
            }
            
            if (lowerQuestion.Contains("active") || lowerQuestion.Contains("total"))
            {
                return new[]
                {
                    "What is the age and condition distribution of these vehicles?",
                    "Which vehicles are approaching their next maintenance or renewal cycle?",
                    "Show me the geographic distribution of these vehicles by branch",
                    "What is the total asset value and insurance coverage of this fleet?"
                };
            }
            
            // General intelligent questions
            return new[]
            {
                "Show me vehicles with multiple compliance issues requiring immediate attention",
                "What are the upcoming renewal deadlines for the next 90 days?",
                "Generate a cost analysis report for fleet maintenance and compliance",
                "Which vehicle categories have the highest operational risk exposure?"
            };
        }

        private string[] GetDefaultFollowUpQuestions(string originalQuestion, string language = "en")
        {
            if (language == "hi")
            {
                return new string[]
                {
                    "मुझे सभी वाहन दिखाएं जिनके फिटनेस प्रमाणपत्र समाप्त हो गए हैं पंजीकरण विवरण के साथ",
                    "गिनती करें कि कितने वाहनों को बीमा, फिटनेस, या PUC के लिए नवीनीकरण प्रमाणपत्र की आवश्यकता है",
                    "बीमा पॉलिसियों की सूची जो अगले 30 दिनों में समाप्त होने वाली हैं पॉलिसी जानकारी के साथ",
                    "सक्रिय वाहन दिखाएं शाखा स्थान के अनुसार उनकी वर्तमान परिचालन स्थिति के साथ"
                };
            }
            
            if (language == "gu")
            {
                return new string[]
                {
                    "મને બધા વાહનો દર્શાવો જેના ફિટનેસ પ્રમાણપત્ર સમાપ્ત થઈ ગયા છે નોંધણી વિગતો સાથે",
                    "ગણતરી કરો કે કેટલા વાહનોને વીમા, ફિટનેસ, અથવા PUC માટે નવીનીકરણ પ્રમાણપત્રોની જરૂર છે",
                    "વીમા પોલિસીઓની યાદી જે આગામના 30 દિવસમાં સમાપ્ત થવાની છે પોલિસી માહિતી સાથે",
                    "સક્રિય વાહનો શાખા સ્થાન મુજબ વ્યવસ્થિત દર્શાવો તેમની વર્તમાન ઓપરેશનલ સ્થિતિ સાથે"
                };
            }
            
            return new string[]
            {
                "Show me all vehicles that have expired fitness certificates with registration details",
                "Count how many vehicles need renewal certificates for insurance, fitness, or PUC",
                "List insurance policies that are expiring in the next 30 days with policy information",
                "Show active vehicles organized by branch location with their current operational status"
            };
        }

        private async Task<object> ExecuteQuery(string sqlQuery)
        {
            // Clean and validate the SQL query
            sqlQuery = sqlQuery.Trim();
            
            // Remove any JSON wrapper if present
            if (sqlQuery.StartsWith("{") && sqlQuery.EndsWith("}"))
            {
                sqlQuery = ExtractSQLFromResponse(sqlQuery);
            }
            
            sqlQuery = sqlQuery.Trim();
            
            if (!sqlQuery.ToUpper().StartsWith("SELECT"))
            {
                throw new Exception("Only SELECT queries are allowed");
            }

            // Clean up any remaining placeholders
            sqlQuery = sqlQuery.Replace(":tenant_id", "'00000000-0000-0000-0000-000000000000'")
                              .Replace(":start_date", "CURRENT_DATE")
                              .Replace(":end_date", "CURRENT_DATE + INTERVAL '30 days'")
                              .Replace(":registration_no", "''")
                              .Replace("[ONLY_ADD_DATE_FILTER_IF_MENTIONED]", "")
                              .Replace("[ONLY_ADD_BRANCH_FILTER_IF_MENTIONED]", "")
                              .Replace("[ADD TIME FILTER HERE IF USER MENTIONS ANY TIME PERIOD]", "")
                              .Replace("[ADD BRANCH FILTER HERE IF USER MENTIONS ANY BRANCH NAME]", "")
                              .Trim();

            using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            
            var results = await connection.QueryAsync(sqlQuery);
            return results;
        }

        [HttpGet("examples")]
        public IActionResult GetExamples()
        {
            var examples = new[]
            {
                "Show vehicles with expired PUC certificates",
                "Find insurance policies expiring in next 30 days",
                "List vehicles with expired fitness certificates",
                "Count total vehicles",
                "Count vehicles by type",
                "Find vehicle by registration number HR01AB1234",
                "Show vehicles missing permits",
                "Show compliance status by vehicle type",
                "List vehicles due for fitness renewal",
                "Show vehicle distribution by company"
            };

            return Ok(new { examples, success = true });
        }

        [HttpPost("validate")]
        public async Task<IActionResult> ValidateQuery([FromBody] ValidateRequest request)
        {
            try
            {
                var sqlQuery = await GenerateSQLFromNaturalLanguage(request.Question);
                
                using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                
                using var command = new NpgsqlCommand($"EXPLAIN {sqlQuery}", connection);
                await command.ExecuteNonQueryAsync();
                
                return Ok(new { 
                    query = sqlQuery, 
                    valid = true, 
                    success = true 
                });
            }
            catch (Exception ex)
            {
                return Ok(new { 
                    error = ex.Message, 
                    valid = false, 
                    success = false 
                });
            }
        }
        
        private string DetermineQueryType(string question)
        {
            var lowerQuestion = question.ToLower();
            
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                return "expired_insurance";
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("fitness"))
                return "expired_fitness";
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("puc"))
                return "expired_puc";
            if (lowerQuestion.Contains("active") && lowerQuestion.Contains("vehicle"))
                return "active_vehicles";
            if (lowerQuestion.Contains("renewal"))
                return "renewal_certificates";
            if (lowerQuestion.Contains("pending"))
                return "pending_documents";
            if (lowerQuestion.Contains("client contract") || lowerQuestion.Contains("contract"))
                return "client_contracts";
            if (lowerQuestion.Contains("count") || lowerQuestion.Contains("total"))
                return "count_query";
                
            return "general_query";
        }
        
        private string GetFriendlyErrorMessage(string technicalError, string language = "en")
        {
            var lowerError = technicalError.ToLower();
            
            if (language == "hi")
            {
                if (lowerError.Contains("relation") && lowerError.Contains("does not exist"))
                    return "क्षमा करें, मैं आपके प्रश्न को समझने में असमर्थ हूं। कृपया वाहन, बीमा, फिटनेस, या PUC प्रमाणपत्र के बारे में पूछें।";
                if (lowerError.Contains("syntax error") || lowerError.Contains("invalid"))
                    return "मैं आपके प्रश्न को सही तरीके से समझ नहीं पाया। कृपया अपना प्रश्न दोबारा लिखें।";
                if (lowerError.Contains("connection") || lowerError.Contains("timeout"))
                    return "डेटाबेस से कनेक्शन में समस्या है। कृपया कुछ देर बाद पुनः प्रयास करें।";
                return "कुछ तकनीकी समस्या हुई है। कृपया कुछ देर बाद पुनः प्रयास करें या अपना प्रश्न दोबारा लिखें।";
            }
            
            if (language == "gu")
            {
                if (lowerError.Contains("relation") && lowerError.Contains("does not exist"))
                    return "માફ કરશો, હું તમારા પ્રશ્નને સમજવામાં અસમર્થ છું. કૃપયા વાહન, વીમો, ફિટનેસ, અથવા PUC પ્રમાણપત્ર વિશે પૂછો.";
                if (lowerError.Contains("syntax error") || lowerError.Contains("invalid"))
                    return "હું તમારા પ્રશ્નને યોગ્ય રીતે સમજી શક્યો નથી. કૃપયા તમારો પ્રશ્ન ફરીથી લખો.";
                if (lowerError.Contains("connection") || lowerError.Contains("timeout"))
                    return "ડેટાબેસ સાથે કનેક્શનમાં સમસ્યા છે. કૃપયા થોડી વાર પછી ફરીથી પ્રયાસ કરો.";
                return "કોઈ તકનીકી સમસ્યા આવી છે. કૃપયા થોડી વાર પછી ફરીથી પ્રયાસ કરો અથવા તમારો પ્રશ્ન ફરીથી લખો.";
            }
            
            // English messages
            if (lowerError.Contains("relation") && lowerError.Contains("does not exist"))
                return "I'm having trouble understanding your question. Please ask about vehicles, insurance, fitness certificates, or PUC certificates.";
            if (lowerError.Contains("syntax error") || lowerError.Contains("invalid"))
                return "I couldn't process your question properly. Please try rephrasing your question.";
            if (lowerError.Contains("connection") || lowerError.Contains("timeout"))
                return "There's a temporary connection issue with the database. Please try again in a moment.";
            if (lowerError.Contains("openai") || lowerError.Contains("api"))
                return "I'm experiencing some technical difficulties. Please try again or rephrase your question.";
                
            return "Something went wrong while processing your request. Please try again or rephrase your question.";
        }
        
        private string GenerateFallbackQuery(string question)
        {
            var lowerQuestion = question.ToLower();
            
            // Simple fallback queries for common requests
            if (lowerQuestion.Contains("maintenance") || lowerQuestion.Contains("cost"))
                return "SELECT 'Maintenance data not available in current schema' AS message;";
            if (lowerQuestion.Contains("expired") && lowerQuestion.Contains("insurance"))
                return "SELECT vr.registration_no AS \"Registration Number\", i.end_date AS \"Expiry Date\" FROM vehicle_registration vr JOIN insurance i ON vr.id = i.vehicle_id WHERE i.end_date < CURRENT_DATE LIMIT 10;";
            if (lowerQuestion.Contains("active") && lowerQuestion.Contains("vehicle"))
                return "SELECT COUNT(*) AS \"Total Active Vehicles\" FROM vehicle_registration WHERE LOWER(status) = 'active';";
            if (lowerQuestion.Contains("count") || lowerQuestion.Contains("total"))
                return "SELECT COUNT(*) AS \"Total Records\" FROM vehicle_registration;";
            if (lowerQuestion.Contains("fitness"))
                return "SELECT vr.registration_no AS \"Registration Number\", f.end_date AS \"Fitness Expiry\" FROM vehicle_registration vr JOIN fitness f ON vr.id = f.vehicle_id ORDER BY f.end_date DESC LIMIT 10;";
            if (lowerQuestion.Contains("puc"))
                return "SELECT vr.registration_no AS \"Registration Number\", p.end_date AS \"PUC Expiry\" FROM vehicle_registration vr JOIN puc p ON vr.id = p.vehicle_id ORDER BY p.end_date DESC LIMIT 10;";
                
            return "SELECT 'Query processed successfully' AS message, COUNT(*) AS total FROM vehicle_registration;";
        }
        
        private List<Dictionary<string, object>> ConvertToDict(object data)
        {
            var results = new List<Dictionary<string, object>>();
            foreach (var item in (System.Collections.IEnumerable)data)
            {
                var dict = new Dictionary<string, object>();
                if (item is IDictionary<string, object> existingDict)
                {
                    foreach (var kvp in existingDict)
                        dict[kvp.Key] = kvp.Value;
                }
                else
                {
                    var props = item.GetType().GetProperties();
                    foreach (var prop in props)
                        dict[prop.Name] = prop.GetValue(item);
                }
                results.Add(dict);
            }
            return results;
        }
    }

    public class QueryRequest
    {
        public string Question { get; set; } = "";
        public string? SessionId { get; set; }
        public string Language { get; set; } = "en";
    }
    
    public class ConversationContext
    {
        public string? LastQuery { get; set; }
        public string? LastSqlQuery { get; set; }
        public object? LastResults { get; set; }
        public DateTime LastTimestamp { get; set; }
        public string? LastQueryType { get; set; } // e.g., "expired_insurance", "active_vehicles"
        public Dictionary<string, object> QueryMetadata { get; set; } = new();
    }

    public class ValidateRequest
    {
        public string Question { get; set; } = "";
    }
    
    public class ExportRequest
    {
        public string SqlQuery { get; set; } = "";
        public string FileName { get; set; } = "";
    }
}