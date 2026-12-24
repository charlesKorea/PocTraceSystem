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
        if (window.PocTrace && PocTrace.settings && typeof PocTrace.settings.applyHeaderTheme === 'function') {
            PocTrace.settings.applyHeaderTheme();
            return;
        }
        if (window.PocTrace && PocTrace.theme && typeof PocTrace.theme.toggleResolved === 'function') {
            PocTrace.theme.toggleResolved();
            return;
        }
        const next = document.documentElement.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
        if (window.PocTracePrefs) {
            PocTracePrefs.setTheme(next);
            PocTracePrefs.commit();
            return;
        }
        try { localStorage.setItem('poc_theme', next); } catch (e) {}
    });

    $('#lang-selector').on('change', function() {
        const next = $(this).val();
        if (window.PocTrace && PocTrace.settings && typeof PocTrace.settings.applyHeaderLang === 'function') {
            PocTrace.settings.applyHeaderLang(next);
            return;
        }
        if (window.PocTracePrefs) {
            PocTracePrefs.setLang(next);
            PocTracePrefs.commit();
            if (typeof window.applyLanguage === 'function') window.applyLanguage();
            return;
        }
        try { localStorage.setItem('poc_lang', next); } catch (e) {}
        if (typeof window.applyLanguage === 'function') window.applyLanguage();
    });

    const PT = window.PocTrace || {};
    if (PT.shell && typeof PT.shell.mount === 'function') PT.shell.mount();
    if (PT.theme && typeof PT.theme.mount === 'function') PT.theme.mount();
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
    } else if (typeof IS_OVERVIEW !== 'undefined' && IS_OVERVIEW === true && typeof PT.renderOverview === 'function') {
        PT.renderOverview();
    } else if (typeof IS_SUMMARY !== 'undefined' && IS_SUMMARY === true && PT.connectivity && typeof PT.connectivity.renderSummary === 'function') {
        PT.connectivity.renderSummary(
            typeof SUMMARY_DATA !== 'undefined' ? SUMMARY_DATA : [],
            typeof HISTORY_DATA_MAP !== 'undefined' ? HISTORY_DATA_MAP : {}
        );
    } else if (PT.modules && PT.modules.currentId() === 'connectivity' && PT.connectivity && typeof PT.connectivity.renderDetail === 'function'
        && typeof REPORT_DATA !== 'undefined' && typeof REPORT_META !== 'undefined') {
        PT.connectivity.renderDetail(REPORT_DATA, REPORT_META, typeof HISTORY_DATA !== 'undefined' ? HISTORY_DATA : []);
    } else if ((typeof IS_EXAMPLE_PAGE !== 'undefined' && IS_EXAMPLE_PAGE === true) || (PT.modules && PT.modules.currentId() === 'example')) {
        if (typeof PT.renderExamplePage === 'function') PT.renderExamplePage();
    }

    if (typeof PT.rebuildLineNav === 'function') PT.rebuildLineNav();
    if (window.PocTracePrefs && typeof PocTracePrefs.href === 'function') {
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
