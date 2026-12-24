'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    const getLineName = (dbName) => (PT && typeof PT.getLineName === 'function')
        ? PT.getLineName(dbName)
        : String(dbName || '').toUpperCase();
    const formatNum = (n) => n ? n.toLocaleString() : '0';
    function T(key) {
        return (typeof window.T === 'function') ? window.T(key) : key;
    }

    function historyRows(history) {
        return (history || []).filter(function (row) { return row && row.Date; })
            .slice().sort(function (a, b) { return String(a.Date).localeCompare(String(b.Date)); });
    }

    function statQp(row) {
        if (!row) return null;
        if (row.RatePoc != null && row.RatePoc !== '') {
            const saved = Number(row.RatePoc);
            if (!isNaN(saved)) return saved;
        }
        const total = Number(row.TotalPoc);
        const pass = Number(row.PassPoc);
        if (total > 0 && !isNaN(pass)) return pass / total * 100;
        return null;
    }

    function signedPoint(value) {
        if (value == null || isNaN(value)) return '';
        const rounded = (Math.round(value * 10) / 10).toFixed(1);
        return (value > 0 ? '+' : '') + rounded + '%p';
    }

    function latestHistoryDate(historyMap) {
        let latest = '';
        Object.keys(historyMap || {}).forEach(function (key) {
            historyRows(historyMap[key]).forEach(function (row) {
                if (String(row.Date) > latest) latest = String(row.Date);
            });
        });
        return latest;
    }

    function topErrorText(historyMap) {
        const totals = {};
        Object.keys(historyMap || {}).forEach(function (key) {
            const rows = historyRows(historyMap[key]);
            const last = rows.length ? rows[rows.length - 1] : null;
            const stats = last && last.ErrorTypeStats ? last.ErrorTypeStats : {};
            Object.keys(stats).forEach(function (name) {
                const title = String(name || '').replace(/\s+/g, ' ').trim();
                if (!title || title === '+') return;
                totals[title] = (totals[title] || 0) + (Number(stats[title]) || 0);
            });
        });
        return Object.keys(totals).map(function (name) { return { name: name, value: totals[name] }; })
            .filter(function (item) { return item.value > 0; })
            .sort(function (a, b) { return b.value - a.value; })
            .slice(0, 2);
    }

    function portfolioStats(data, historyMap) {
        const live = (data || []).filter(function (db) { return db && !db.Failed; });
        let diffSum = 0;
        let diffCount = 0;
        let qpSum = 0;
        let qpCount = 0;
        const dropped = [];
        live.forEach(function (db) {
            const totalPoc = Number(db.TotalPoc) || 0;
            const qp = totalPoc > 0 ? (Number(db.PassPocCount) / totalPoc) * 100 : statQp(historyRows(historyMap[db.DbName]).slice(-1)[0]);
            if (qp != null && !isNaN(qp)) { qpSum += qp; qpCount++; }
            const rows = historyRows(historyMap[db.DbName]);
            const prev = rows.length >= 2 ? statQp(rows[rows.length - 2]) : null;
            if (prev != null && !isNaN(qp)) {
                diffSum += (qp - prev);
                diffCount++;
                if (qp < prev) dropped.push(getLineName(db.DbName));
            }
        });
        return {
            portfolio: qpCount ? (qpSum / qpCount) : 0,
            qpCount: qpCount,
            delta: diffCount ? (diffSum / diffCount) : null,
            dropped: dropped
        };
    }

    function renderSummaryPage(data, historyMap) {
        const asof = latestHistoryDate(historyMap);
        const generated = (typeof SUMMARY_META !== 'undefined' && SUMMARY_META && SUMMARY_META.genDate) ? SUMMARY_META.genDate : '';
        $('#meta-date').text((asof ? (T('meta_asof') + ' ' + asof) : '') + (generated ? (' · ' + T('meta_gen') + ' ' + generated) : ''));

        const stats = portfolioStats(data, historyMap);
        const portfolio = stats.portfolio;
        const delta = stats.delta;
        const deltaText = delta == null ? '' : (T('exec_vs') + ' ' + signedPoint(delta));
        const droppedText = stats.dropped.length ? (T('exec_dropped') + ' ' + stats.dropped.join(', ')) : T('exec_flat');
        const tops = topErrorText(historyMap);
        const topText = tops.length
            ? (T('exec_top') + ' ' + tops.map(function (item) { return item.name + ' ' + formatNum(item.value); }).join(' · '))
            : T('chart_error_top_empty');
        const brief = T('exec_point') + ' ' + portfolio.toFixed(1) + '% ' + deltaText;

        const html = `
        <section class="exec-brief">
            <h2 class="exec-title">${brief}</h2>
            <p class="exec-sub">${droppedText}</p>
            <p class="exec-sub">${topText}</p>
        </section>
        <div class="print-sheet">
            <h1>${brief}</h1>
            <p>${droppedText}</p>
            <p>${topText}</p>
        </div>
        <div class="row screen-block" id="summary-cards"></div>
        <div class="row screen-block">
            <div class="col-12 mb-3">
                <div class="chart-container-wrapper">
                    <div class="d-flex justify-content-between align-items-start mb-2 flex-wrap gap-2">
                        <h5 class="fw-bold mb-0">${T('chart_trend_comparative')}</h5>
                        <div class="btn-group" role="group" id="comp-trend-buttons">
                            <button type="button" class="btn btn-outline-secondary btn-sm active" data-mode="week">${T('chart_range_week')}</button>
                            <button type="button" class="btn btn-outline-secondary btn-sm" data-mode="month">${T('chart_range_month')}</button>
                            <button type="button" class="btn btn-outline-secondary btn-sm" data-mode="year">${T('chart_range_year')}</button>
                        </div>
                    </div>
                    <div id="compLineChart" class="chart-body-lg"></div>
                </div>
            </div>
        </div>
        <div class="row screen-block">
            <div class="col-12 mb-3">
                <div class="chart-container-wrapper">
                    <h5 class="fw-bold mb-2">${T('chart_throughput')}</h5>
                    <div id="censusBoard" class="census-board"></div>
                </div>
            </div>
        </div>
    `;
        $('#main-container').html(html);

        (data || []).forEach(db => {
            if (db.Failed) {
                const lineName = getLineName(db.DbName);
                const err = (db.Error || 'DB query failed').toString();
                $('#summary-cards').append(`
            <div class="col-md-6 col-lg-4 mb-4">
                <div class="card shadow-sm h-100 border-top border-4 border-danger">
                    <div class="card-header bg-white">
                        <h5 class="fw-bold text-danger mb-0">${lineName}</h5>
                    </div>
                    <div class="card-body">
                        <div class="small text-danger fw-bold mb-2">이 라인은 이번 배치에서 실패했습니다. 이전 리포트는 갱신되지 않았습니다.</div>
                        <div class="small text-muted">${err}</div>
                    </div>
                </div>
            </div>`);
                return;
            }
            const lineName = getLineName(db.DbName);
            const totalPoc = db.TotalPoc || 0;
            const pocPassPercent = totalPoc > 0 ? ((db.PassPocCount / totalPoc) * 100).toFixed(1) : '0.0';
            const rows = historyRows(historyMap[db.DbName]);
            const prev = rows.length >= 2 ? statQp(rows[rows.length - 2]) : null;
            const currentRate = Number(pocPassPercent);
            const down = prev != null && !isNaN(currentRate) && currentRate < prev;
            const spark = rows.slice(-14).map(function (row) { return statQp(row); }).filter(function (value) { return value != null && !isNaN(value); });
            const deltaLabel = prev == null || isNaN(currentRate) ? '' : signedPoint(currentRate - prev);
            const sparkId = 'spark-' + String(db.DbName || '').replace(/[^a-zA-Z0-9_-]/g, '');
            const lineColor = (window.PocTrace && window.PocTrace.lineColor) ? window.PocTrace.lineColor(db.DbName) : '#6CB6FF';
            $('#summary-cards').append(`
            <div class="col-12 col-md-6 col-xl-3 mb-3">
                <a class="line-card ${down ? 'is-down' : 'is-quiet'}" href="report_${db.DbName}.html">
                    <div class="line-card-head"><span>${lineName}</span><span>${deltaLabel}</span></div>
                    <div class="line-card-qp">${pocPassPercent}%</div>
                    <div class="line-card-metrics"><span>${T('label_quality_point')}</span><span>${T('label_eq_count')} ${formatNum(db.TotalEquip || 0)}</span><span>${T('label_issues')} ${formatNum(db.TotalIssues || 0)}</span></div>
                    <div class="spark" id="${sparkId}"></div>
                </a>
            </div>`);
            if (window.PocTrace && typeof window.PocTrace.renderSparkline === 'function')
                window.PocTrace.renderSparkline(document.getElementById(sparkId), spark, down, lineColor);
        });

        initSummaryCharts(historyMap);
    }

    function renderDetailPage(dto, meta, history) {
        const lineName = getLineName(meta.dbName);
        document.title = `Report [${lineName}]`;
        const rows = historyRows(history);
        const asof = rows.length ? rows[rows.length - 1].Date : '';
        $('#meta-date').text((asof ? (T('meta_asof') + ' ' + asof) : '') + (meta.genDate ? (' · ' + T('meta_gen') + ' ' + meta.genDate) : ''));

        const eqList = dto.Equipments || [];
        const passEq = eqList.filter(e => e.Result === 'PASS').length;
        const failEq = eqList.length - passEq;
        const huEq = eqList.filter(e => (Number(e.HookupFail) || 0) > 0).length;
        const totalPoc = eqList.reduce((sum, e) => sum + (e.TotalPoc || 0), 0);
        const passPoc = eqList.reduce((sum, e) => sum + (e.PassPoc || 0), 0);
        const pocRate = totalPoc > 0 ? ((passPoc / totalPoc) * 100) : 0;
        const totalIssues = eqList.reduce((sum, e) => sum + (e.IssueCount || 0), 0);
        const qp = pocRate;
        const prev = rows.length >= 2 ? statQp(rows[rows.length - 2]) : null;
        const deltaText = prev == null ? '' : (T('exec_vs') + ' ' + signedPoint(qp - prev));
        const brief = lineName + ' · ' + T('label_quality_point') + ' ' + qp.toFixed(1) + '% ' + deltaText
            + ' · ' + T('label_issues') + ' ' + formatNum(totalIssues);
        const ranked = Object.keys(dto.ErrorStats || {}).map(function (name) {
            return { name: String(name).trim(), value: Number(dto.ErrorStats[name]) || 0 };
        }).filter(function (item) { return item.name && item.name !== '+' && item.value > 0; })
          .sort(function (a, b) { return b.value - a.value; }).slice(0, 2);
        const topText = ranked.length
            ? (T('exec_top') + ' ' + ranked.map(function (item) { return item.name + ' ' + formatNum(item.value); }).join(' · '))
            : T('chart_error_top_empty');
        const filterMode = failEq > 0 ? 'FAIL' : 'ALL';
        if (window.PocTrace) window.PocTrace.state.resultFilter = filterMode;
        const chip = function (mode, label, count, extra) {
            return '<button type="button" class="filter-chip ' + (extra || '') + (filterMode === mode ? ' active' : '') + '" data-filter="' + mode + '">' + label + ' ' + formatNum(count) + '</button>';
        };

        const html = `
        <section class="exec-brief">
            <div class="exec-head">
                <h2 class="exec-title">${brief}</h2>
                <div class="filter-chips" id="result-filter-group">
                    ${chip('FAIL', T('filter_fail'), failEq, 'fail')}
                    ${chip('ALL', T('filter_all'), eqList.length, '')}
                    ${chip('PASS', T('filter_pass'), passEq, 'pass')}
                    ${chip('HU', T('filter_hu'), huEq, '')}
                </div>
            </div>
            <p class="exec-sub">${topText}</p>
        </section>
        <div class="print-sheet">
            <h1>${brief}</h1>
            <p>${topText}</p>
            <p>${prev != null && qp < prev ? lineName : T('exec_flat')}</p>
        </div>
        <div class="chart-container-wrapper screen-block mb-4">
            <!--
            H/U No 검증 공간. 상위 2개 오류 추이가 이 칸을 쓴다.
            <h5 class="fw-bold">${T('label_hu_validation')}</h5>
            <div id="pieChartHookup" class="chart-body"></div>
            -->
            <div class="d-flex justify-content-between align-items-start mb-2 flex-wrap gap-2">
                <h5 class="fw-bold mb-0">${T('chart_error_top')}</h5>
                <div class="btn-group" role="group" id="error-top-range">
                    <button type="button" class="btn btn-outline-secondary btn-sm active" data-range="week">${T('chart_error_range_week')}</button>
                    <button type="button" class="btn btn-outline-secondary btn-sm" data-range="month">${T('chart_error_range_month')}</button>
                </div>
            </div>
            <p class="text-muted small mb-1" id="errorTopHint"></p>
            <div id="errorTopTrend" class="chart-body-trend"></div>
        </div>
        <div class="screen-block">
            <div class="chart-container-wrapper position-relative mb-4">
                <div class="d-flex justify-content-between mb-2">
                    <h5 class="fw-bold">${T('chart_trend_dual')}</h5>
                    <div class="btn-group" role="group" id="trend-buttons">
                        <button type="button" class="btn btn-outline-secondary btn-sm active" data-mode="week">${T('chart_range_week_line')}</button>
                        <button type="button" class="btn btn-outline-secondary btn-sm" data-mode="month">${T('chart_range_month')}</button>
                        <button type="button" class="btn btn-outline-secondary btn-sm" data-mode="year">${T('chart_range_year')}</button>
                    </div>
                </div>
                <div id="lineChart" class="chart-trend-lg"></div>
            </div>
            <div class="chart-container-wrapper mb-4">
                <h5 class="fw-bold">${T('chart_error')}</h5>
                <div id="pieChartError" class="chart-body chart-body-pie"></div>
            </div>
            <div class="chart-container-wrapper mb-4">
                <div class="d-flex justify-content-between align-items-center mb-2">
                    <h5 class="fw-bold mb-0">${T('chart_process')}</h5>
                    <div class="btn-group" role="group" id="process-mode">
                        <button type="button" class="btn btn-outline-secondary btn-sm active" data-mode="top">${T('proc_top3')}</button>
                        <button type="button" class="btn btn-outline-secondary btn-sm" data-mode="all">${T('proc_all')}</button>
                        <button type="button" class="btn btn-outline-secondary btn-sm" data-mode="nine">${T('proc_nine')}</button>
                    </div>
                </div>
                <div id="barChart" class="chart-body-lg"></div>
            </div>
            <div class="chart-container-wrapper mb-4">
                <h5 class="fw-bold mb-1">${T('chart_placement_year')}</h5>
                <p class="text-muted small mb-2">${T('chart_placement_hint')}</p>
                <div id="placementYearChart" class="chart-body-lg"></div>
            </div>
            <div class="card shadow-sm"><div class="card-body"><table id="mainTable" class="table table-hover w-100"></table></div></div>
        </div>
    `;
        $('#main-container').html(html);
        window.currentHistory = history;
        if (window.PocTrace) window.PocTrace.state.processMode = 'top';
        initDetailCharts(dto, history);
        initGrid(dto.Equipments, meta.dbName);
    }

    PT.connectivity = {
        historyRows: historyRows,
        statQp: statQp,
        portfolioStats: portfolioStats,
        renderSummary: renderSummaryPage,
        renderDetail: renderDetailPage
    };
    window.historyRows = historyRows;
    window.statQp = statQp;
    window.renderSummaryPage = renderSummaryPage;
    window.renderDetailPage = renderDetailPage;
})(window.PocTrace);
