// Enhanced Table Functionality with Search and Visualization
class TableEnhancer {
    constructor() {
        this.currentTableData = null;
        this.filteredData = null;
        this.currentFilters = {};
        this.visualizationPanel = null;
    }

    enhanceTable(tableContainer, tableData) {
        this.currentTableData = tableData;
        this.filteredData = [...tableData];
        
        // Add search and filter controls
        this.addTableControls(tableContainer);
        
        // Create enhanced table with search functionality
        this.createEnhancedTable(tableContainer);
        
        // Add visualization panel
        this.createVisualizationPanel(tableContainer);
    }

    addTableControls(container) {
        const controlsDiv = document.createElement('div');
        controlsDiv.className = 'table-controls';
        controlsDiv.innerHTML = `
            <div class="row mb-3">
                <div class="col-md-6">
                    <div class="search-container">
                        <input type="text" class="form-control" id="globalSearch" 
                               placeholder="Search across all columns..." 
                               onkeyup="tableEnhancer.performGlobalSearch(this.value)">
                        <i class="fas fa-search search-icon"></i>
                    </div>
                </div>
                <div class="col-md-6">
                    <div class="filter-controls">
                        <select class="form-select" id="columnFilter" onchange="tableEnhancer.showColumnFilter(this.value)">
                            <option value="">Filter by column...</option>
                            ${Object.keys(this.currentTableData[0] || {}).map(key => 
                                `<option value="${key}">${this.formatColumnName(key)}</option>`
                            ).join('')}
                        </select>
                    </div>
                </div>
            </div>
            <div class="row mb-2">
                <div class="col-12">
                    <div id="activeFilters" class="active-filters"></div>
                </div>
            </div>
            <div class="row mb-2">
                <div class="col-12">
                    <div id="columnFilterContainer" class="column-filter-container" style="display: none;"></div>
                </div>
            </div>
        `;
        
        container.insertBefore(controlsDiv, container.firstChild);
    }

    createEnhancedTable(container) {
        const tableWrapper = document.createElement('div');
        tableWrapper.className = 'enhanced-table-wrapper';
        tableWrapper.innerHTML = `
            <div class="table-info">
                <span id="tableInfo">Showing ${this.filteredData.length} of ${this.currentTableData.length} records</span>
                <div class="table-actions">
                    <button class="btn btn-sm btn-outline-primary" onclick="tableEnhancer.toggleVisualization()">
                        <i class="fas fa-chart-bar"></i> Toggle Insights
                    </button>
                    <button class="btn btn-sm btn-outline-secondary" onclick="tableEnhancer.exportFiltered('csv')">
                        <i class="fas fa-download"></i> Export Filtered
                    </button>
                </div>
            </div>
            <div class="table-responsive">
                <table class="table table-striped enhanced-table" id="enhancedTable">
                    <thead></thead>
                    <tbody></tbody>
                </table>
            </div>
        `;
        
        container.appendChild(tableWrapper);
        this.renderTable();
    }

    createVisualizationPanel(container) {
        this.visualizationPanel = document.createElement('div');
        this.visualizationPanel.className = 'visualization-panel';
        this.visualizationPanel.innerHTML = `
            <div class="visualization-content">
                <div class="panel-header">
                    <h6><i class="fas fa-chart-line"></i> Data Insights Dashboard</h6>
                    <button class="btn btn-sm btn-outline-secondary" onclick="tableEnhancer.closeVisualization()">
                        <i class="fas fa-times"></i>
                    </button>
                </div>
                <div class="panel-content">
                    <div class="insights-summary" id="insightsSummary"></div>
                    <div class="dashboard-container" id="dashboardContainer">
                        <div class="chart-grid" id="chartGrid"></div>
                    </div>
                    <div class="data-stats" id="dataStats"></div>
                </div>
            </div>
        `;
        
        this.visualizationPanel.style.display = 'none';
        container.appendChild(this.visualizationPanel);
    }

    performGlobalSearch(searchTerm) {
        if (!searchTerm.trim()) {
            this.filteredData = [...this.currentTableData];
        } else {
            this.filteredData = this.currentTableData.filter(row => {
                return Object.values(row).some(value => 
                    String(value).toLowerCase().includes(searchTerm.toLowerCase())
                );
            });
        }
        
        this.renderTable();
        this.updateVisualization();
        this.updateTableInfo();
    }

    showColumnFilter(columnName) {
        const container = document.getElementById('columnFilterContainer');
        
        if (!columnName) {
            container.style.display = 'none';
            return;
        }

        const uniqueValues = [...new Set(this.currentTableData.map(row => row[columnName]))];
        const isNumeric = uniqueValues.every(val => !isNaN(parseFloat(val)) && isFinite(val));
        
        if (isNumeric) {
            this.createNumericFilter(container, columnName, uniqueValues);
        } else {
            this.createCategoricalFilter(container, columnName, uniqueValues);
        }
        
        container.style.display = 'block';
    }

    createCategoricalFilter(container, columnName, values) {
        container.innerHTML = `
            <div class="categorical-filter">
                <label class="form-label">${this.formatColumnName(columnName)} Filter:</label>
                <div class="filter-options">
                    ${values.slice(0, 10).map(value => `
                        <div class="form-check form-check-inline">
                            <input class="form-check-input" type="checkbox" 
                                   id="filter_${columnName}_${value}" 
                                   value="${value}"
                                   onchange="tableEnhancer.applyCategoricalFilter('${columnName}', this)">
                            <label class="form-check-label" for="filter_${columnName}_${value}">
                                ${value} (${this.currentTableData.filter(row => row[columnName] === value).length})
                            </label>
                        </div>
                    `).join('')}
                    ${values.length > 10 ? `<div class="text-muted">... and ${values.length - 10} more</div>` : ''}
                </div>
                <button class="btn btn-sm btn-primary mt-2" onclick="tableEnhancer.applyFilter('${columnName}')">
                    Apply Filter
                </button>
                <button class="btn btn-sm btn-outline-secondary mt-2 ms-2" onclick="tableEnhancer.clearFilter('${columnName}')">
                    Clear
                </button>
            </div>
        `;
    }

    createNumericFilter(container, columnName, values) {
        const numericValues = values.map(v => parseFloat(v)).filter(v => !isNaN(v));
        const min = Math.min(...numericValues);
        const max = Math.max(...numericValues);
        
        container.innerHTML = `
            <div class="numeric-filter">
                <label class="form-label">${this.formatColumnName(columnName)} Range:</label>
                <div class="row">
                    <div class="col-md-5">
                        <input type="number" class="form-control" id="min_${columnName}" 
                               placeholder="Min" min="${min}" max="${max}" value="${min}">
                    </div>
                    <div class="col-md-2 text-center">
                        <span class="form-text">to</span>
                    </div>
                    <div class="col-md-5">
                        <input type="number" class="form-control" id="max_${columnName}" 
                               placeholder="Max" min="${min}" max="${max}" value="${max}">
                    </div>
                </div>
                <div class="mt-2">
                    <button class="btn btn-sm btn-primary" onclick="tableEnhancer.applyNumericFilter('${columnName}')">
                        Apply Range
                    </button>
                    <button class="btn btn-sm btn-outline-secondary ms-2" onclick="tableEnhancer.clearFilter('${columnName}')">
                        Clear
                    </button>
                </div>
            </div>
        `;
    }

    applyCategoricalFilter(columnName, checkbox) {
        if (!this.currentFilters[columnName]) {
            this.currentFilters[columnName] = { type: 'categorical', values: [] };
        }
        
        if (checkbox.checked) {
            this.currentFilters[columnName].values.push(checkbox.value);
        } else {
            this.currentFilters[columnName].values = this.currentFilters[columnName].values.filter(v => v !== checkbox.value);
        }
    }

    applyNumericFilter(columnName) {
        const minVal = parseFloat(document.getElementById(`min_${columnName}`).value);
        const maxVal = parseFloat(document.getElementById(`max_${columnName}`).value);
        
        this.currentFilters[columnName] = {
            type: 'numeric',
            min: minVal,
            max: maxVal
        };
        
        this.applyAllFilters();
    }

    applyFilter(columnName) {
        this.applyAllFilters();
        this.updateActiveFilters();
    }

    applyAllFilters() {
        this.filteredData = this.currentTableData.filter(row => {
            return Object.keys(this.currentFilters).every(column => {
                const filter = this.currentFilters[column];
                const value = row[column];
                
                if (filter.type === 'categorical') {
                    return filter.values.length === 0 || filter.values.includes(String(value));
                } else if (filter.type === 'numeric') {
                    const numValue = parseFloat(value);
                    return numValue >= filter.min && numValue <= filter.max;
                }
                return true;
            });
        });
        
        this.renderTable();
        this.updateVisualization();
        this.updateTableInfo();
    }

    clearFilter(columnName) {
        delete this.currentFilters[columnName];
        this.applyAllFilters();
        this.updateActiveFilters();
        document.getElementById('columnFilterContainer').style.display = 'none';
        document.getElementById('columnFilter').value = '';
    }

    updateActiveFilters() {
        const container = document.getElementById('activeFilters');
        const filterTags = Object.keys(this.currentFilters).map(column => {
            const filter = this.currentFilters[column];
            let filterText = '';
            
            if (filter.type === 'categorical') {
                filterText = `${this.formatColumnName(column)}: ${filter.values.join(', ')}`;
            } else if (filter.type === 'numeric') {
                filterText = `${this.formatColumnName(column)}: ${filter.min} - ${filter.max}`;
            }
            
            return `
                <span class="badge bg-primary me-2 mb-1">
                    ${filterText}
                    <button type="button" class="btn-close btn-close-white ms-1" 
                            onclick="tableEnhancer.clearFilter('${column}')" aria-label="Close"></button>
                </span>
            `;
        }).join('');
        
        container.innerHTML = filterTags;
    }

    renderTable() {
        const table = document.getElementById('enhancedTable');
        const thead = table.querySelector('thead');
        const tbody = table.querySelector('tbody');
        
        if (this.filteredData.length === 0) {
            thead.innerHTML = '';
            tbody.innerHTML = '<tr><td colspan="100%" class="text-center text-muted">No data matches your filters</td></tr>';
            return;
        }
        
        // Render header
        const headers = Object.keys(this.filteredData[0]);
        thead.innerHTML = `
            <tr>
                ${headers.map(header => `
                    <th class="sortable" onclick="tableEnhancer.sortTable('${header}')">
                        ${this.formatColumnName(header)}
                        <i class="fas fa-sort sort-icon"></i>
                    </th>
                `).join('')}
            </tr>
        `;
        
        // Render body
        tbody.innerHTML = this.filteredData.map(row => `
            <tr>
                ${headers.map(header => `<td>${row[header] || '-'}</td>`).join('')}
            </tr>
        `).join('');
    }

    sortTable(column) {
        const isNumeric = this.filteredData.every(row => !isNaN(parseFloat(row[column])) && isFinite(row[column]));
        
        this.filteredData.sort((a, b) => {
            if (isNumeric) {
                return parseFloat(a[column]) - parseFloat(b[column]);
            } else {
                return String(a[column]).localeCompare(String(b[column]));
            }
        });
        
        this.renderTable();
    }

    toggleVisualization() {
        if (this.visualizationPanel.style.display === 'none') {
            this.visualizationPanel.style.display = 'block';
            this.updateVisualization();
        } else {
            this.visualizationPanel.style.display = 'none';
        }
    }

    closeVisualization() {
        this.visualizationPanel.style.display = 'none';
    }

    updateVisualization() {
        if (this.visualizationPanel.style.display === 'none') return;
        
        this.generateInsights();
        this.generateDashboard();
        this.generateStats();
    }

    generateInsights() {
        const summary = document.getElementById('insightsSummary');
        const totalRecords = this.filteredData.length;
        const columns = Object.keys(this.filteredData[0] || {});
        
        const insights = [
            `📊 Showing ${totalRecords} records`,
            `📋 ${columns.length} columns analyzed`,
            this.getTopInsight()
        ].filter(Boolean);
        
        summary.innerHTML = `
            <div class="insights-list">
                ${insights.map(insight => `<div class="insight-item">${insight}</div>`).join('')}
            </div>
        `;
    }

    getTopInsight() {
        if (this.filteredData.length === 0) return null;
        
        const columns = Object.keys(this.filteredData[0]);
        const textColumns = columns.filter(col => 
            this.filteredData.some(row => isNaN(parseFloat(row[col])))
        );
        
        if (textColumns.length > 0) {
            const column = textColumns[0];
            const counts = {};
            this.filteredData.forEach(row => {
                counts[row[column]] = (counts[row[column]] || 0) + 1;
            });
            
            const topValue = Object.keys(counts).reduce((a, b) => counts[a] > counts[b] ? a : b);
            return `🔝 Most common ${this.formatColumnName(column)}: ${topValue} (${counts[topValue]} records)`;
        }
        
        return null;
    }

    generateDashboard() {
        const chartGrid = document.getElementById('chartGrid');
        if (!chartGrid || this.filteredData.length === 0) return;
        
        const columns = Object.keys(this.filteredData[0]);
        const hasFilters = Object.keys(this.currentFilters).length > 0;
        const charts = [];
        
        if (hasFilters) {
            columns.forEach(column => {
                if (this.hasVariation(column)) {
                    charts.push(this.createColumnChart(column));
                }
            });
        } else {
            columns.forEach(column => {
                charts.push(this.createColumnChart(column));
            });
        }
        
        this.renderDashboard(chartGrid, charts);
    }
    
    hasVariation(column) {
        const uniqueValues = new Set(this.filteredData.map(row => row[column]));
        return uniqueValues.size > 1;
    }
    
    createColumnChart(column) {
        const isNumeric = this.filteredData.every(row => !isNaN(parseFloat(row[column])) && isFinite(row[column]));
        
        if (isNumeric) {
            const values = this.filteredData.map(row => parseFloat(row[column]));
            const bins = this.createHistogramBins(values, 8);
            
            return {
                title: this.formatColumnName(column),
                type: 'bar',
                data: {
                    labels: bins.labels,
                    datasets: [{
                        data: bins.counts,
                        backgroundColor: '#06B6D4',
                        borderRadius: 4
                    }]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: { legend: { display: false } },
                    scales: { y: { beginAtZero: true } }
                }
            };
        } else {
            const counts = {};
            this.filteredData.forEach(row => {
                counts[row[column]] = (counts[row[column]] || 0) + 1;
            });
            
            const entries = Object.entries(counts).sort((a, b) => b[1] - a[1]).slice(0, 10);
            
            return {
                title: this.formatColumnName(column),
                type: entries.length <= 5 ? 'doughnut' : 'bar',
                data: {
                    labels: entries.map(([key]) => key),
                    datasets: [{
                        data: entries.map(([, value]) => value),
                        backgroundColor: ['#4F46E5', '#06B6D4', '#10B981', '#F59E0B', '#EF4444', '#8B5CF6', '#EC4899', '#6B7280', '#84CC16', '#F97316']
                    }]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: { 
                        legend: { 
                            display: entries.length <= 5,
                            position: 'bottom', 
                            labels: { boxWidth: 12, font: { size: 10 } } 
                        } 
                    }
                }
            };
        }
    }
    
    renderDashboard(container, charts) {
        const gridClass = charts.length === 1 ? 'single-chart' : 
                         charts.length === 2 ? 'two-charts' : 
                         charts.length <= 4 ? 'multi-charts' : 'many-charts';
        
        container.className = `chart-grid ${gridClass}`;
        container.innerHTML = '';
        
        charts.forEach((chart, index) => {
            const chartDiv = document.createElement('div');
            chartDiv.className = 'chart-item';
            chartDiv.innerHTML = `
                <div class="chart-header">
                    <h6>${chart.title}</h6>
                </div>
                <div class="chart-canvas-container">
                    <canvas id="chart_${index}"></canvas>
                </div>
            `;
            container.appendChild(chartDiv);
            
            setTimeout(() => {
                const canvas = document.getElementById(`chart_${index}`);
                if (canvas) {
                    new Chart(canvas.getContext('2d'), {
                        type: chart.type,
                        data: chart.data,
                        options: chart.options
                    });
                }
            }, 100);
        });
    }

    createHistogramBins(values, binCount = 10) {
        const min = Math.min(...values);
        const max = Math.max(...values);
        const binSize = (max - min) / binCount;
        
        const bins = Array(binCount).fill(0);
        const labels = [];
        
        for (let i = 0; i < binCount; i++) {
            const binStart = min + i * binSize;
            const binEnd = min + (i + 1) * binSize;
            labels.push(`${binStart.toFixed(1)}-${binEnd.toFixed(1)}`);
        }
        
        values.forEach(value => {
            const binIndex = Math.min(Math.floor((value - min) / binSize), binCount - 1);
            bins[binIndex]++;
        });
        
        return { labels, counts: bins };
    }

    generateStats() {
        const statsContainer = document.getElementById('dataStats');
        
        if (this.filteredData.length === 0) {
            statsContainer.innerHTML = '<div class="text-muted">No data to analyze</div>';
            return;
        }
        
        const columns = Object.keys(this.filteredData[0]);
        const numericColumns = columns.filter(col => 
            this.filteredData.every(row => !isNaN(parseFloat(row[col])) && isFinite(row[col]))
        );
        
        const stats = numericColumns.slice(0, 3).map(column => {
            const values = this.filteredData.map(row => parseFloat(row[column]));
            const sum = values.reduce((a, b) => a + b, 0);
            const avg = sum / values.length;
            const min = Math.min(...values);
            const max = Math.max(...values);
            
            return `
                <div class="stat-item">
                    <strong>${this.formatColumnName(column)}</strong><br>
                    <small>Avg: ${avg.toFixed(2)} | Min: ${min} | Max: ${max}</small>
                </div>
            `;
        }).join('');
        
        statsContainer.innerHTML = `<div class="stats-grid">${stats}</div>`;
    }

    updateTableInfo() {
        const info = document.getElementById('tableInfo');
        if (info) {
            info.textContent = `Showing ${this.filteredData.length} of ${this.currentTableData.length} records`;
        }
    }

    exportFiltered(format) {
        if (this.filteredData.length === 0) {
            alert('No data to export');
            return;
        }
        
        if (format === 'csv') {
            const headers = Object.keys(this.filteredData[0]).join(',');
            const rows = this.filteredData.map(row => Object.values(row).join(','));
            const csvContent = [headers, ...rows].join('\n');
            
            const blob = new Blob([csvContent], { type: 'text/csv' });
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = `filtered_data_${new Date().toISOString().slice(0,19).replace(/:/g, '-')}.csv`;
            document.body.appendChild(a);
            a.click();
            document.body.removeChild(a);
            window.URL.revokeObjectURL(url);
        }
    }

    formatColumnName(key) {
        return key
            .replace(/_/g, ' ')
            .replace(/([A-Z])/g, ' $1')
            .trim()
            .split(' ')
            .map(word => word.charAt(0).toUpperCase() + word.slice(1).toLowerCase())
            .join(' ');
    }
}

// Global instance
const tableEnhancer = new TableEnhancer();