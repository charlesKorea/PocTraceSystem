/**
 * PocTrace Interactive Report App (V2.3 - UX Final)
 */

'use strict';

// lodash, dayjs는 window 객체에서 직접 접근 (스크립트 로드 순서 보장됨)
const _ = window._;
const dayjs = window.dayjs;

const LINE_ALIAS = { 'x1': 'X1', 'x2': 'X2-PH1', 'x2_2': 'X2-PH2', 'x2_m': 'X2-M' };
const getLineName = (dbName) => (window.PocTrace && typeof PocTrace.getLineName === 'function')
    ? PocTrace.getLineName(dbName)
    : (LINE_ALIAS[dbName] || String(dbName || '').toUpperCase());
const formatNum = (n) => n ? n.toLocaleString() : '0';

// T 함수는 lang.js가 window.T로 제공하므로 그대로 사용
// (lang.js가 먼저 로드되므로 window.T가 이미 정의됨)

$(document).ready(function () {
    console.log("PocTrace App V2.3 Started.");
    // 1. Language Init
    const savedLang = (window.PocTracePrefs && typeof PocTracePrefs.getLang === 'function')
        ? PocTracePrefs.getLang()
        : 'ko';
    $('#lang-selector').val(savedLang);
    // lang.js가 window에 등록한 함수 사용
    if (typeof window.applyLanguage === 'function') {
        window.applyLanguage();
    }

    const themeDark = document.documentElement.getAttribute('data-theme') === 'dark';
    $('#theme-toggle').attr('aria-pressed', themeDark ? 'true' : 'false');
    $('#theme-toggle').on('click', function () {
        const next = document.documentElement.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
        if (window.PocTracePrefs) {
            PocTracePrefs.setTheme(next);
            PocTracePrefs.commit();
            return;
        }
        try { localStorage.setItem('poc_theme', next); } catch (e) {}
        location.reload();
    });

    $('#lang-selector').on('change', function() {
        const next = $(this).val();
        if (window.PocTracePrefs) {
            PocTracePrefs.setLang(next);
            PocTracePrefs.commit();
            return;
        }
        try { localStorage.setItem('poc_lang', next); } catch (e) {}
        location.reload();
    });

    const PT = window.PocTrace || {};
    if (PT.shell && typeof PT.shell.mount === 'function') PT.shell.mount();
    const reportAdmin = document.documentElement.getAttribute('data-admin') === '1';
    if (!reportAdmin && (
        (typeof IS_RULES_PAGE !== 'undefined' && IS_RULES_PAGE === true) ||
        (typeof IS_PROGRESS_PAGE !== 'undefined' && IS_PROGRESS_PAGE === true)
    )) {
        $('#main-container').html('<div class="chart-container-wrapper"><h3 class="fw-bold">' + T('admin_only_page') + '</h3></div>');
    } else if (typeof IS_RULES_PAGE !== 'undefined' && IS_RULES_PAGE === true && typeof PT.renderRulesPage === 'function') {
        PT.renderRulesPage(
            typeof RULES_CATALOG !== 'undefined' ? RULES_CATALOG : [],
            typeof RULES_HISTORY !== 'undefined' ? RULES_HISTORY : [],
            typeof RULES_META !== 'undefined' ? RULES_META : {}
        );
    } else if (typeof IS_PROGRESS_PAGE !== 'undefined' && IS_PROGRESS_PAGE === true && typeof PT.renderProgressPage === 'function') {
        PT.renderProgressPage(
            typeof PROGRESS_DATA !== 'undefined' ? PROGRESS_DATA : [],
            typeof PROGRESS_HISTORY !== 'undefined' ? PROGRESS_HISTORY : [],
            typeof PROGRESS_META !== 'undefined' ? PROGRESS_META : {}
        );
    } else if (typeof IS_SUMMARY !== 'undefined' && IS_SUMMARY === true) {
        renderSummaryPage(SUMMARY_DATA, typeof HISTORY_DATA_MAP !== 'undefined' ? HISTORY_DATA_MAP : {});
    } else if (typeof REPORT_DATA !== 'undefined' && typeof REPORT_META !== 'undefined') {
        renderDetailPage(REPORT_DATA, REPORT_META, typeof HISTORY_DATA !== 'undefined' ? HISTORY_DATA : []);
    }

    if (typeof PT.rebuildLineNav === 'function') PT.rebuildLineNav();
    if (window.PocTracePrefs && !PocTracePrefs.storageOk && typeof PocTracePrefs.href === 'function') {
        $('a[href]').each(function () {
            const href = $(this).attr('href');
            const next = PocTracePrefs.href(href);
            if (next && next !== href) $(this).attr('href', next);
        });
    }
    if (typeof PT.mountCommandBar === 'function') PT.mountCommandBar();
    applyNavAlias();

    window.addEventListener('resize', () => PT.state.charts.forEach(c => c && !c.isDisposed() && c.resize()));

    $(document).on('click', '#trend-buttons .btn', function() {
        if (PT.filters && typeof PT.filters.savePeriod === 'function') PT.filters.savePeriod($(this).data('mode'));
        window.updateTrend($(this).data('mode'));
    });
    $(document).on('click', '#comp-trend-buttons .btn', function() {
        if (PT.filters && typeof PT.filters.savePeriod === 'function') PT.filters.savePeriod($(this).data('mode'));
        PT.updateSummaryTrend($(this).data('mode'));
    });
    $(document).on('click', '#error-top-range .btn', function() {
        $('#error-top-range .btn').removeClass('active');
        $(this).addClass('active');
        const args = PT.state.errorTopArgs || {};
        if (typeof PT.renderTopErrorTrend === 'function')
            PT.renderTopErrorTrend(args.errorStats, args.history, $(this).data('range'));
    });
    $(document).on('click', '#result-filter-group button', function() {
        $('#result-filter-group button').removeClass('active');
        $(this).addClass('active');
        if (PT.filters && typeof PT.filters.saveResult === 'function') PT.filters.saveResult($(this).data('filter'));
        if (typeof PT.setResultFilter === 'function') PT.setResultFilter($(this).data('filter'));
        if (typeof PT.scrollToNode === 'function') PT.scrollToNode('#mainTable');
    });
    $(document).on('toggle', '#exec-fold', function() {
        if (!this.open) return;
        setTimeout(function () {
            (PT.state.charts || []).forEach(function (chart) {
                if (chart && !chart.isDisposed()) chart.resize();
            });
        }, 0);
    });
    if (PT.shell && typeof PT.shell.afterRender === 'function') PT.shell.afterRender();
});


function applyNavAlias() {
    $('.nav-link').each(function() {
        const text = $(this).text().trim();
        // ?�스?�에 x1, x2 ?�이 ?�함?�어 ?�으�?Alias�?교체
        for (const [key, value] of Object.entries(LINE_ALIAS)) {
            if (text.toLowerCase().includes(key.toLowerCase() + ' line')) {
                // "x1 Line" -> "X1 Line"
                $(this).html($(this).html().replace(new RegExp(key, 'i'), value.split(' ')[0])); 
                // ?��? ?�순?�게: $(this).text(value); �???��?�도 ??(?�이�??��? 주의)
            }
        }
        // report_x1.html ?�의 링크?�서??Alias ?�용???�해, 
        // href ?�성??보고 ?�스?��? 강제�?맞추??로직?????�실??
        const href = $(this).attr('href');
        if (href && href.includes('report_')) {
            const dbKey = href.replace('report_', '').replace('.html', '');
            if (LINE_ALIAS[dbKey]) {
                const iconHtml = $(this).find('i').prop('outerHTML') || ''; // ?�이�??��?
                $(this).html(`${iconHtml} ${LINE_ALIAS[dbKey]}`);
            }
        }
    });
}

// ==========================================
// 2. Summary Page (Executive Dashboard)
// ==========================================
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

function renderSummaryPage(data, historyMap) {
    const asof = latestHistoryDate(historyMap);
    const generated = (typeof SUMMARY_META !== 'undefined' && SUMMARY_META && SUMMARY_META.genDate) ? SUMMARY_META.genDate : '';
    $('#meta-date').text((asof ? (T('meta_asof') + ' ' + asof) : '') + (generated ? (' · ' + T('meta_gen') + ' ' + generated) : ''));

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
    const portfolio = qpCount ? (qpSum / qpCount) : 0;
    const delta = diffCount ? (diffSum / diffCount) : null;
    const deltaText = delta == null ? '' : (T('exec_vs') + ' ' + signedPoint(delta));
    const droppedText = dropped.length ? (T('exec_dropped') + ' ' + dropped.join(', ')) : T('exec_flat');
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

    // Cards Generation
    data.forEach(db => {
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

    // Charts Generation
    initSummaryCharts(historyMap);
}

// ==========================================
// 3. Detail Page (Report)
// ==========================================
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
