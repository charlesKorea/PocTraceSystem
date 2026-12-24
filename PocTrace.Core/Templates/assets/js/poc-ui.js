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

    PT.ui = {
        empty: function (el, message) {
            var host = typeof el === 'string' ? document.querySelector(el) : el;
            if (!host) return;
            var text = message || t('module_empty', '표시할 검수 데이터가 없습니다.');
            host.innerHTML = '<div class="module-empty text-muted">' + String(text) + '</div>';
        },
        kpi: function (el, items) {
            var host = typeof el === 'string' ? document.querySelector(el) : el;
            if (!host) return;
            var rows = items || [];
            if (!rows.length) {
                this.empty(host);
                return;
            }
            var html = '<div class="module-kpi-row">';
            for (var i = 0; i < rows.length; i++) {
                var item = rows[i] || {};
                html += '<div class="module-kpi"><div class="module-kpi-label">' +
                    String(item.label || '') + '</div><div class="module-kpi-value">' +
                    String(item.value == null ? '' : item.value) + '</div></div>';
            }
            html += '</div>';
            host.innerHTML = html;
        },
        filter: function (el, chips, onPick) {
            var host = typeof el === 'string' ? document.querySelector(el) : el;
            if (!host) return;
            host.innerHTML = '';
            (chips || []).forEach(function (chip) {
                var btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'btn btn-sm btn-outline-secondary module-filter';
                btn.textContent = chip && chip.label ? chip.label : '';
                btn.setAttribute('data-filter', chip && chip.id ? chip.id : '');
                btn.addEventListener('click', function () {
                    if (typeof onPick === 'function') onPick(chip);
                });
                host.appendChild(btn);
            });
        },
        chart: function (el, option) {
            var host = typeof el === 'string' ? document.querySelector(el) : el;
            if (!host || !window.echarts) return null;
            var chart = window.echarts.init(host);
            if (option) chart.setOption(option);
            PT.state = PT.state || { charts: [] };
            PT.state.charts = PT.state.charts || [];
            PT.state.charts.push(chart);
            return chart;
        },
        grid: function (el, columns, rows) {
            var host = typeof el === 'string' ? document.querySelector(el) : el;
            if (!host) return null;
            var cols = columns || [];
            var data = rows || [];
            if (!data.length) {
                this.empty(host);
                return null;
            }
            var table = document.createElement('table');
            table.className = 'table table-sm module-grid';
            var head = '<thead><tr>';
            cols.forEach(function (col) {
                head += '<th>' + String((col && (col.title || col.data)) || '') + '</th>';
            });
            head += '</tr></thead>';
            table.innerHTML = head + '<tbody></tbody>';
            host.innerHTML = '';
            host.appendChild(table);
            if (window.jQuery && jQuery.fn && typeof jQuery.fn.DataTable === 'function') {
                return jQuery(table).DataTable({
                    data: data,
                    columns: cols,
                    paging: true,
                    searching: true,
                    info: false
                });
            }
            return table;
        }
    };
})(window.PocTrace);
