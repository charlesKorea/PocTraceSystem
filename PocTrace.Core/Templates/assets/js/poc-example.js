'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    var gridApi = null;
    var bound = false;
    var charts = { line: null, bar: null, donut: null, heat: null };
    var periodChoice = '';
    var resultChoice = '';

    function t(key, fallback) {
        if (typeof window.T === 'function') {
            var text = window.T(key);
            if (text && text !== key) return text;
        }
        return fallback || key;
    }

    function token(name, fallback) {
        if (PT.cssToken) return PT.cssToken(name, fallback);
        if (PT.theme && PT.theme.token) return PT.theme.token(name, fallback);
        return fallback;
    }

    function rows() {
        return (typeof EXAMPLE_ROWS !== 'undefined' && Array.isArray(EXAMPLE_ROWS)) ? EXAMPLE_ROWS : null;
    }

    function history() {
        return (typeof EXAMPLE_HISTORY !== 'undefined' && Array.isArray(EXAMPLE_HISTORY)) ? EXAMPLE_HISTORY : [];
    }

    function summary() {
        return (typeof EXAMPLE_SUMMARY !== 'undefined' && EXAMPLE_SUMMARY) ? EXAMPLE_SUMMARY : null;
    }

    function meta() {
        return (typeof EXAMPLE_META !== 'undefined' && EXAMPLE_META) ? EXAMPLE_META : {};
    }

    function period() {
        if (periodChoice) return periodChoice;
        return PT.filters && PT.filters.period ? PT.filters.period() : 'week';
    }

    function resultFilter() {
        if (resultChoice) return resultChoice === 'ALL' ? '' : resultChoice;
        return PT.filters && PT.filters.result ? PT.filters.result() : '';
    }

    function filteredRows() {
        var list = rows() || [];
        var wantPeriod = period();
        var wantResult = String(resultFilter() || '').toUpperCase();
        return list.filter(function (row) {
            if (!row) return false;
            if (wantPeriod === 'week' && row.Period === 'month') return false;
            if (wantResult === 'FAIL' && row.Result !== 'FAIL') return false;
            if (wantResult === 'PASS' && row.Result !== 'PASS') return false;
            return true;
        });
    }

    function shellHtml() {
        return '' +
            '<div class="example-banner">' + t('example_banner', '개발용 예제 모듈입니다. 운영 검수 결과가 아닙니다.') + '</div>' +
            '<div id="example-status"></div>' +
            '<div id="example-kpi" class="page-slot"></div>' +
            '<div class="example-filters">' +
            '<div id="example-period"></div>' +
            '<div id="example-result"></div>' +
            '<div id="example-lines" class="example-lines"></div>' +
            '</div>' +
            '<div class="example-charts">' +
            '<div id="example-line" class="example-chart"></div>' +
            '<div id="example-bar" class="example-chart"></div>' +
            '<div id="example-donut" class="example-chart"></div>' +
            '<div id="example-heat" class="example-chart"></div>' +
            '</div>' +
            '<div id="example-grid"></div>' +
            '<div id="example-drill" class="example-drill" hidden></div>';
    }

    function paintFilters() {
        if (!PT.ui) return;
        PT.ui.filter('#example-period', [
            { id: 'week', label: t('chart_range_week', '1주') },
            { id: 'month', label: t('chart_range_month', '1달') },
            { id: 'year', label: t('chart_range_year', '1년') }
        ], function (chip) {
            periodChoice = chip.id;
            if (PT.filters && PT.filters.savePeriod) PT.filters.savePeriod(chip.id);
            paintBody();
        });
        PT.ui.filter('#example-result', [
            { id: 'ALL', label: t('filter_all', '전체') },
            { id: 'FAIL', label: 'FAIL' },
            { id: 'PASS', label: 'PASS' }
        ], function (chip) {
            resultChoice = chip.id;
            if (PT.filters && PT.filters.saveResult) PT.filters.saveResult(chip.id === 'ALL' ? '' : chip.id);
            paintBody();
        });
        var host = document.getElementById('example-lines');
        if (!host) return;
        var current = meta().dbName || 'ALL';
        var html = '<a class="example-line' + (current === 'ALL' ? ' is-on' : '') + '" href="example.html">' + t('filter_all', '전체') + '</a>';
        var lines = (typeof AVAILABLE_LINES !== 'undefined' && AVAILABLE_LINES) ? AVAILABLE_LINES : [];
        lines.forEach(function (db) {
            html += '<a class="example-line' + (current === db ? ' is-on' : '') + '" href="example_' + db + '.html">' + db + '</a>';
        });
        host.innerHTML = html;
    }

    function paintKpi(list) {
        var snap = summary() || {};
        var fail = 0;
        list.forEach(function (row) { if (row.Result === 'FAIL') fail++; });
        var rate = list.length ? ((list.length - fail) * 100 / list.length) : 0;
        PT.ui.kpi('#example-kpi', [
            { label: t('example_kpi_rate', '예제 합격률'), value: rate.toFixed(1) + '%' },
            { label: t('ov_target', '검수 대상'), value: String(list.length) },
            { label: t('ov_errors', '오류'), value: String(snap.ErrorCount != null ? fail : fail) },
            { label: t('ov_last_inspect', '마지막 검수'), value: snap.LastDate || '-' }
        ]);
    }

    function chartOptionBase() {
        return {
            textStyle: { color: token('--text-main', '#3a4254') },
            tooltip: { trigger: 'axis' }
        };
    }

    function paintCharts(list) {
        var hist = history();
        var dates = hist.map(function (item) { return item.Date; });
        var rates = hist.map(function (item) { return item.Rate; });
        var processes = {};
        var issues = {};
        list.forEach(function (row) {
            processes[row.Process] = (processes[row.Process] || 0) + 1;
            if (row.Issue) issues[row.Issue] = (issues[row.Issue] || 0) + 1;
        });
        charts.line = PT.ui.chart('#example-line', {
            title: { text: t('example_chart_line', '예제 추세'), textStyle: { color: token('--text-main', '#3a4254'), fontSize: 12 } },
            tooltip: { trigger: 'axis' },
            xAxis: { type: 'category', data: dates, axisLabel: { color: token('--chart-muted', '#5c6570') } },
            yAxis: { type: 'value', axisLabel: { color: token('--chart-muted', '#5c6570') } },
            series: [{ type: 'line', data: rates, color: token('--chart-1', '#6CB6FF') }]
        });
        charts.bar = PT.ui.chart('#example-bar', {
            title: { text: t('example_chart_bar', '공정별 수량'), textStyle: { color: token('--text-main', '#3a4254'), fontSize: 12 } },
            tooltip: { trigger: 'axis' },
            xAxis: { type: 'category', data: Object.keys(processes), axisLabel: { color: token('--chart-muted', '#5c6570') } },
            yAxis: { type: 'value', axisLabel: { color: token('--chart-muted', '#5c6570') } },
            series: [{ type: 'bar', data: Object.keys(processes).map(function (key) { return processes[key]; }), color: token('--chart-2', '#FF9BB8') }]
        });
        charts.donut = PT.ui.chart('#example-donut', {
            title: { text: t('example_chart_donut', '오류 구성'), textStyle: { color: token('--text-main', '#3a4254'), fontSize: 12 } },
            tooltip: { trigger: 'item' },
            series: [{
                type: 'pie',
                radius: ['42%', '68%'],
                data: Object.keys(issues).map(function (key, index) {
                    var colors = ['--chart-1', '--chart-2', '--chart-3', '--chart-4'];
                    return { name: key, value: issues[key], itemStyle: { color: token(colors[index % colors.length], '#6CB6FF') } };
                })
            }]
        });
        var heatLines = [];
        var heatProcs = Object.keys(processes);
        list.forEach(function (row) {
            if (heatLines.indexOf(row.Line) < 0) heatLines.push(row.Line);
        });
        var heat = [];
        heatLines.forEach(function (line, y) {
            heatProcs.forEach(function (proc, x) {
                var count = 0;
                list.forEach(function (row) {
                    if (row.Line === line && row.Process === proc && row.Result === 'FAIL') count++;
                });
                heat.push([x, y, count]);
            });
        });
        charts.heat = PT.ui.chart('#example-heat', {
            title: { text: t('example_chart_heat', '라인·공정 오류'), textStyle: { color: token('--text-main', '#3a4254'), fontSize: 12 } },
            tooltip: { position: 'top' },
            xAxis: { type: 'category', data: heatProcs, axisLabel: { color: token('--chart-muted', '#5c6570') } },
            yAxis: { type: 'category', data: heatLines, axisLabel: { color: token('--chart-muted', '#5c6570') } },
            visualMap: { min: 0, max: 6, calculable: false, orient: 'horizontal', left: 'center', bottom: 0, inRange: { color: [token('--surface-2', '#fffaf3'), token('--primary-color', '#5b8def')] } },
            series: [{ type: 'heatmap', data: heat }]
        });
    }

    function paintGrid(list) {
        gridApi = PT.ui.grid('#example-grid', [
            { title: t('header_eqp', '설비'), data: 'Tag' },
            { title: t('rail_lines', '라인'), data: 'Line' },
            { title: t('header_proc', '공정'), data: 'Process' },
            { title: t('header_res', '결과'), data: 'Result' },
            { title: t('header_issue', '오류'), data: 'IssueCount' },
            { title: t('example_issue', '오류 내용'), data: 'Issue' }
        ], list);
        var host = document.getElementById('example-grid');
        if (host && !bound) {
            host.addEventListener('click', function (ev) {
                var tr = ev.target.closest('tr');
                if (!tr || !gridApi) return;
                var data = gridApi.row(tr).data();
                if (!data) return;
                openDrill(data);
            });
            bound = true;
        }
    }

    function openDrill(row) {
        var host = document.getElementById('example-drill');
        if (!host) return;
        host.hidden = false;
        host.innerHTML = '<strong>' + row.Tag + '</strong> · ' + row.Line + ' · ' + row.Process +
            '<div>' + (row.Issue || t('example_no_issue', '오류 없음')) + '</div>' +
            '<button type="button" class="settings-btn" id="example-drill-close">' + t('settings_cancel', '닫기') + '</button>';
        var close = document.getElementById('example-drill-close');
        if (close) close.onclick = function () { host.hidden = true; };
    }

    function paintBody() {
        var list = filteredRows();
        if (!list.length) {
            PT.ui.empty('#example-kpi');
            PT.ui.empty('#example-grid');
            return;
        }
        paintKpi(list);
        paintCharts(list);
        paintGrid(list);
    }

    PT.renderExamplePage = function () {
        var main = document.getElementById('main-container');
        if (!main || !PT.ui) return;
        PT.ui.loading(main);
        try {
            if (typeof EXAMPLE_ROWS === 'undefined') {
                PT.ui.error(main, t('module_error', '화면을 열지 못했습니다.'));
                return;
            }
            main.innerHTML = shellHtml();
            var list = rows();
            if (!list || !list.length) {
                PT.ui.empty(main, t('module_empty', '표시할 검수 데이터가 없습니다.'));
                return;
            }
            paintFilters();
            paintBody();
            if (PT.shell && PT.shell.decorateLinks) PT.shell.decorateLinks();
        } catch (err) {
            PT.ui.error(main, t('module_error', '화면을 열지 못했습니다.'));
        }
    };

    window.addEventListener('poc-theme-change', function () {
        if (typeof IS_EXAMPLE_PAGE === 'undefined' || IS_EXAMPLE_PAGE !== true) return;
        if (!document.getElementById('example-line')) return;
        paintCharts(filteredRows());
    });
})(window.PocTrace);
