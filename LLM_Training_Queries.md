# LLM Training Document: Vehicle Management System Query Patterns

## Core Entity Relationships

### Primary Tables
- `vehicle_registration` - Main vehicle data with registration details
- `puc` - Pollution Under Control certificates
- `insurance` - Vehicle insurance policies  
- `fitness` - Fitness certificates
- `permit` - Vehicle permits
- `mv_tax` - Motor vehicle tax records
- `client_contract` - Client contracts linked to vehicles

### Master Data Tables
- `static_general_master` - Lookup values (vehicle types, statuses, etc.)
- `static_master_group` - Groups for lookup data
- `mst_facility`, `mst_division`, `mst_branch` - Organizational hierarchy
- `vendor` - Service providers and suppliers

## Common Query Patterns

### 1. Vehicle Search Patterns
```sql
-- Search by registration number
SELECT * FROM vehicle_registration WHERE registration_no ILIKE '%{search_term}%'

-- Search by chassis/engine number  
SELECT * FROM vehicle_registration WHERE chassis_number ILIKE '%{search_term}%' OR engine_number ILIKE '%{search_term}%'

-- Multi-field vehicle search
SELECT * FROM vehicle_registration 
WHERE registration_no ILIKE '%{term}%' 
   OR chassis_number ILIKE '%{term}%' 
   OR engine_number ILIKE '%{term}%'
```

### 2. Vehicle Count and Statistics
```sql
-- Total vehicle count
SELECT COUNT(*) FROM vehicle_registration WHERE status = 'ACTIVE'

-- Count by registration type
SELECT COUNT(*) FROM vehicle_registration 
WHERE registration_no_type = '{type_id}' AND status = 'ACTIVE'

-- Count by vehicle type
SELECT COUNT(*) FROM vehicle_registration 
WHERE vehicle_type = '{type_id}' AND status = 'ACTIVE'

-- Count by company/division/branch
SELECT COUNT(*) FROM vehicle_registration 
WHERE company = '{company_id}' AND status = 'ACTIVE'
```

### 3. Document Status Queries
```sql
-- Vehicles with expired PUC
SELECT vr.* FROM vehicle_registration vr
LEFT JOIN puc p ON vr.id = p.vehicle_id AND p.status = 'ACTIVE'
WHERE vr.doc_req_puc = true 
  AND vr.status = 'ACTIVE'
  AND p.id IS NULL

-- Vehicles with expired insurance
SELECT vr.* FROM vehicle_registration vr
LEFT JOIN insurance i ON vr.id = i.vehicle_id AND i.status = 'ACTIVE'
WHERE vr.doc_req_insurance = true 
  AND vr.status = 'ACTIVE'
  AND i.id IS NULL

-- Vehicles needing fitness certificates
SELECT vr.* FROM vehicle_registration vr
LEFT JOIN fitness f ON vr.id = f.vehicle_id AND f.status = 'ACTIVE'
WHERE vr.doc_req_fitness = true 
  AND vr.status = 'ACTIVE'
  AND f.id IS NULL
```

### 4. Expiry Tracking Queries
```sql
-- PUC expiring in next 30 days
SELECT p.*, vr.registration_no FROM puc p
JOIN vehicle_registration vr ON p.vehicle_id = vr.id
WHERE p.end_date BETWEEN CURRENT_DATE AND CURRENT_DATE + INTERVAL '30 days'
  AND p.status = 'ACTIVE'

-- Insurance expiring soon
SELECT i.*, vr.registration_no FROM insurance i
JOIN vehicle_registration vr ON i.vehicle_id = vr.id
WHERE i.end_date BETWEEN CURRENT_DATE AND CURRENT_DATE + INTERVAL '30 days'
  AND i.status = 'ACTIVE'

-- Fitness certificates expiring
SELECT f.*, vr.registration_no FROM fitness f
JOIN vehicle_registration vr ON f.vehicle_id = vr.id
WHERE f.end_date BETWEEN CURRENT_DATE AND CURRENT_DATE + INTERVAL '30 days'
  AND f.status = 'ACTIVE'
```

### 5. Master Data Lookups
```sql
-- Get vehicle types
SELECT * FROM static_general_master sgm
JOIN static_master_group smg ON sgm.master_group_id = smg.id
WHERE smg.group_name = 'Vehicle Type'

-- Get vehicle statuses
SELECT * FROM static_general_master sgm
JOIN static_master_group smg ON sgm.master_group_id = smg.id
WHERE smg.group_name = 'Vehicle Status'

-- Get RTO offices
SELECT * FROM static_general_master sgm
JOIN static_master_group smg ON sgm.master_group_id = smg.id
WHERE smg.group_name = 'RTO'
```

## Natural Language to SQL Mapping

### Vehicle Information Queries
- "Show all vehicles" → `SELECT * FROM vehicle_registration WHERE status = 'ACTIVE'`
- "Find vehicle with registration {number}" → `SELECT * FROM vehicle_registration WHERE registration_no = '{number}'`
- "List vehicles by company {name}" → Join with company master and filter
- "Count total vehicles" → `SELECT COUNT(*) FROM vehicle_registration WHERE status = 'ACTIVE'`

### Document Status Queries  
- "Vehicles with expired PUC" → Left join with puc table, filter for missing active records
- "Insurance expiring soon" → Join insurance table, filter by end_date range
- "Vehicles needing fitness certificates" → Left join fitness, check for missing records
- "Permit status for vehicles" → Join with permit table

### Compliance and Reporting
- "Vehicles by registration type" → Group by registration_no_type
- "Fleet composition by vehicle type" → Group by vehicle_type with counts
- "Branch-wise vehicle distribution" → Group by branch with counts
- "Monthly registration trends" → Group by registration_date month/year

### Operational Queries
- "Vehicles due for renewal" → Multiple left joins checking expiry dates
- "Compliance dashboard data" → Multiple counts for different document types
- "Vehicle utilization by department" → Join with department, group and count

## Key Filtering Patterns

### Standard Filters
- Always exclude scrapped/sold vehicles: `rto_status NOT IN ('SCRAP', 'SOLD')`
- Active status filter: `status = 'ACTIVE'`
- Branch access control: `branch IN ({accessible_branch_ids})`
- Date range filters: `registration_date BETWEEN '{from}' AND '{to}'`

### Document-Specific Filters
- Active documents only: `status = 'ACTIVE'`
- Latest document per vehicle: `ORDER BY end_date DESC LIMIT 1`
- Expired documents: `end_date < CURRENT_DATE AND status != 'INACTIVE'`

## Common Aggregations

### Count Queries
```sql
-- By category
SELECT category_field, COUNT(*) as count
FROM vehicle_registration 
WHERE status = 'ACTIVE'
GROUP BY category_field

-- With date ranges
SELECT DATE_TRUNC('month', registration_date) as month, COUNT(*)
FROM vehicle_registration
WHERE registration_date BETWEEN '{from}' AND '{to}'
GROUP BY month
ORDER BY month
```

### Status Distribution
```sql
SELECT 
  CASE 
    WHEN doc_req_puc AND puc_active.id IS NULL THEN 'PUC Required'
    WHEN doc_req_insurance AND ins_active.id IS NULL THEN 'Insurance Required'
    ELSE 'Compliant'
  END as compliance_status,
  COUNT(*) as count
FROM vehicle_registration vr
LEFT JOIN puc puc_active ON vr.id = puc_active.vehicle_id AND puc_active.status = 'ACTIVE'
LEFT JOIN insurance ins_active ON vr.id = ins_active.vehicle_id AND ins_active.status = 'ACTIVE'
WHERE vr.status = 'ACTIVE'
GROUP BY compliance_status
```

## Query Optimization Tips

1. **Always use indexes**: registration_no, chassis_number, engine_number are indexed
2. **Filter early**: Apply status and branch filters first
3. **Use appropriate joins**: LEFT JOIN for optional relationships
4. **Limit results**: Use LIMIT for large datasets
5. **Date comparisons**: Use proper date functions for ranges

## Security Considerations

1. **Read-only access**: Only SELECT queries allowed
2. **Branch filtering**: Always apply branch-level security
3. **Tenant isolation**: Include tenant_id in all queries
4. **No direct user input**: Use parameterized queries only

This training document provides the LLM with comprehensive patterns for generating accurate PostgreSQL queries for the vehicle management system.