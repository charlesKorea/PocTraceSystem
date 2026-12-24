'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    function t(key, fallback) {
        if (typeof window.T === 'function') {
            var text = window.T(key);
            if (text && text !== key) return text;
        }
        return fallback || key;
    }

    function snapshots() {
        if (typeof OVERVIEW_MODULES !== 'undefined' && Array.isArray(OVERVIEW_MODULES))
            return OVERVIEW_MODULES;
        return [];
    }

    function snapshotOf(id) {
        var key = PT.modules && PT.modules.canonicalId ? PT.modules.canonicalId(id) : String(id || '');
        var list = snapshots();
        for (var i = 0; i < list.length; i++) {
            var itemId = PT.modules && PT.modules.canonicalId ? PT.modules.canonicalId(list[i].Id) : list[i].Id;
            if (String(itemId || '').toLowerCase() === String(key || '').toLowerCase())
                return list[i];
        }
        return null;
    }

    function yesterdayOf(dateText) {
        if (!dateText) return '';
        var parts = String(dateText).split('-');
        if (parts.length !== 3) return '';
        var dt = new Date(Number(parts[0]), Number(parts[1]) - 1, Number(parts[2]));
        if (isNaN(dt.getTime())) return '';
        dt.setDate(dt.getDate() - 1);
        var m = dt.getMonth() + 1;
        var d = dt.getDate();
        return dt.getFullYear() + '-' + (m < 10 ? '0' : '') + m + '-' + (d < 10 ? '0' : '') + d;
    }

    function kpiText(snap) {
        if (!snap) return t('ov_missing', '미수집');
        if (snap.KpiState === 'failed') return t('ov_failed', '실패');
        if (snap.KpiState === 'missing') return t('ov_missing', '미수집');
        if (snap.KpiState === 'denom0') return t('ov_denom0', '분모 0');
        if (snap.KpiValue == null || isNaN(Number(snap.KpiValue))) return t('ov_missing', '미수집');
        return Number(snap.KpiValue).toFixed(1) + '%';
    }

    function statusText(status) {
        if (status === 'ok') return t('ov_ok', '정상');
        if (status === 'warn') return t('ov_warn', '주의');
        if (status === 'fail') return t('ov_fail', '실패');
        return t('ov_missing', '미수집');
    }

    function deltaText(snap) {
        if (!snap) return t('ov_no_prev', '직전 검수 없음');
        if (snap.Delta == null || isNaN(Number(snap.Delta))) {
            return snap.LastDate
                ? (t('ov_last_inspect', '마지막 검수') + ' ' + snap.LastDate)
                : t('ov_no_prev', '직전 검수 없음');
        }
        var rounded = (Math.round(Number(snap.Delta) * 10) / 10).toFixed(1);
        var signed = (Number(snap.Delta) > 0 ? '+' : '') + rounded + '%p';
        var prev = snap.PrevDate || '';
        var yday = yesterdayOf(snap.LastDate);
        if (prev && yday && prev !== yday)
            return t('ov_vs_prev', '직전 검수') + ' ' + prev + ' ' + signed;
        if (prev)
            return t('ov_vs_prev', '직전 검수') + ' ' + prev + ' ' + signed;
        return signed;
    }

    function lineQpText(line) {
        if (!line) return t('ov_missing', '미수집');
        if (line.Failed || line.QpState === 'failed') return t('ov_failed', '실패');
        if (line.QpState === 'denom0') return t('ov_denom0', '분모 0');
        if (line.QpState === 'missing' || line.Qp == null || isNaN(Number(line.Qp))) return t('ov_missing', '미수집');
        return Number(line.Qp).toFixed(1) + '%';
    }

    function moduleCard(mod, snap, focused) {
        var href = (snap && snap.Href) || (mod && mod.HtmlPath) || 'index.html';
        var icon = mod && mod.Icon ? mod.Icon : 'bi-grid';
        var name = mod ? PT.modules.label(mod) : (snap && snap.Id) || '';
        var status = snap && snap.Status ? snap.Status : 'missing';
        var html = '<a class="ov-card' + (focused ? ' is-focus' : '') + ' is-' + status + '" href="' + href + '">';
        html += '<div class="ov-card-head"><i class="bi ' + icon + '" aria-hidden="true"></i><strong>' + name + '</strong>';
        html += '<span class="ov-status">' + statusText(status) + '</span></div>';
        html += '<div class="ov-kpi">' + kpiText(snap) + '</div>';
        html += '<div class="ov-meta">';
        if (snap && snap.TargetCount != null)
            html += '<span>' + t('ov_target', '검수 대상') + ' ' + Number(snap.TargetCount).toLocaleString() + '</span>';
        if (snap && snap.ErrorCount != null)
            html += '<span>' + t('ov_errors', '오류') + ' ' + Number(snap.ErrorCount).toLocaleString() + '</span>';
        html += '<span>' + deltaText(snap) + '</span>';
        if (snap && snap.LastDate)
            html += '<span>' + t('ov_last_inspect', '마지막 검수') + ' ' + snap.LastDate + '</span>';
        html += '</div>';
        html += '<div class="spark" id="ov-spark-' + String((mod && mod.Id) || 'mod').replace(/[^a-zA-Z0-9_-]/g, '') + '"></div>';
        html += '<div class="ov-more">' + t('ov_detail', '상세 보기') + '</div>';
        html += '</a>';
        return html;
    }

    function lineCards(snap) {
        var lines = snap && Array.isArray(snap.Lines) ? snap.Lines : [];
        if (!lines.length) return '';
        var html = '<div class="ov-lines">';
        lines.forEach(function (line) {
            if (!line) return;
            var name = PT.getLineName ? PT.getLineName(line.DbName) : line.DbName;
            if (line.Failed) {
                html += '<div class="ov-line is-fail"><strong>' + name + '</strong><span>' + t('ov_failed', '실패') + '</span>';
                html += '<small>' + String(line.Error || '') + '</small></div>';
                return;
            }
            var href = line.LineHref || ('report_' + line.DbName + '.html');
            html += '<a class="ov-line" href="' + href + '"><strong>' + name + '</strong>';
            html += '<span class="ov-line-qp">' + lineQpText(line) + '</span>';
            if (line.Delta != null && !isNaN(Number(line.Delta))) {
                var rounded = (Math.round(Number(line.Delta) * 10) / 10).toFixed(1);
                html += '<span>' + (Number(line.Delta) > 0 ? '+' : '') + rounded + '%p</span>';
            }
            html += '</a>';
        });
        html += '</div>';
        return html;
    }

    PT.renderOverview = function () {
        var inspections = PT.modules ? PT.modules.inspections() : [];
        var generated = (typeof OVERVIEW_META !== 'undefined' && OVERVIEW_META && OVERVIEW_META.genDate) ? OVERVIEW_META.genDate : '';
        var last = '';
        snapshots().forEach(function (snap) {
            if (snap && snap.LastDate && String(snap.LastDate) > last) last = String(snap.LastDate);
        });
        $('#meta-date').text((last ? (t('meta_asof', '기준') + ' ' + last) : '') + (generated ? (' · ' + t('meta_gen', '생성') + ' ' + generated) : ''));

        if (!inspections.length) {
            $('#main-container').html('<div class="chart-container-wrapper"><p>' + t('inspect_empty', '표시할 검수 항목이 없습니다.') + '</p></div>');
            return;
        }

        var focused = inspections.length === 1;
        var html = '<section class="ov-board' + (focused ? ' is-single' : ' is-grid') + '">';
        inspections.forEach(function (mod) {
            html += moduleCard(mod, snapshotOf(mod.Id), focused);
        });
        html += '</section>';
        if (focused)
            html += lineCards(snapshotOf(inspections[0].Id));
        $('#main-container').html(html);

        inspections.forEach(function (mod) {
            var snap = snapshotOf(mod.Id);
            var el = document.getElementById('ov-spark-' + String(mod.Id || 'mod').replace(/[^a-zA-Z0-9_-]/g, ''));
            if (el && snap && Array.isArray(snap.Spark) && snap.Spark.length && PT.renderSparkline)
                PT.renderSparkline(el, snap.Spark, snap.Delta != null && Number(snap.Delta) < 0, (PT.lineColor ? PT.lineColor('x1') : '#6CB6FF'));
        });
    };
})(window.PocTrace);
