'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
  const _ = window._;
  const dayjs = window.dayjs;
  const T = window.T;

PT.isDark = function () {
  return document.documentElement.getAttribute('data-theme') === 'dark';
};
PT.isClassicSkin = function () {
  return (document.documentElement.getAttribute('data-theme-id') || 'poc-classic') === 'poc-classic';
};
PT.cssToken = function (name, fallback) {
  if (PT.theme && typeof PT.theme.token === 'function') return PT.theme.token(name, fallback);
  var value = '';
  try { value = getComputedStyle(document.documentElement).getPropertyValue(name); } catch (e) { value = ''; }
  value = (value || '').trim();
  return value || fallback || '';
};
PT.chartInk = function () {
  return PT.cssToken('--chart-ink', PT.isDark() ? '#f5f5f7' : '#1c1c1e');
};
PT.chartMuted = function () {
  return PT.cssToken('--chart-muted', PT.isDark() ? '#d0d0d5' : '#5c6570');
};
PT.chartColor = function (index) {
  var names = ['--chart-1', '--chart-2', '--chart-3', '--chart-4', '--chart-5', '--chart-6'];
  var fallbacks = ['#6CB6FF', '#FF9BB8', '#FFD56A', '#B7A6F5', '#7ED9A8', '#F0B45A'];
  var i = Math.max(0, (Number(index) || 1) - 1) % 6;
  return PT.cssToken(names[i], fallbacks[i]);
};
PT.playPalette = function () {
  if (PT.isClassicSkin()) return ['#6CB6FF', '#FF9BB8', '#FFD56A', '#B7A6F5'];
  return [PT.chartColor(1), PT.chartColor(2), PT.chartColor(3), PT.chartColor(4)];
};
PT.statusChartColor = function (name) {
  var key = String(name || '').toUpperCase();
  if (PT.isClassicSkin()) {
    var classic = { OK: '#22c55e', MISSING: '#ef4444', MISMATCH: '#f97316', TAG_ERROR: '#eab308', DATA_ERROR: '#a855f7' };
    return classic[key] || '#6366f1';
  }
  if (key === 'OK' || key === 'PASS') return PT.cssToken('--success-color', '#22c55e');
  if (key === 'MISSING' || key === 'FAIL') return PT.cssToken('--danger-color', '#ef4444');
  if (key === 'MISMATCH' || key === 'TAG_ERROR') return PT.cssToken('--warn-color', '#f97316');
  if (key === 'DATA_ERROR') return PT.cssToken('--info-color', '#a855f7');
  return PT.chartColor(1);
};

const toNum = function (v) {
  if (v == null || v === '') return null;
  const n = Number(v);
  return Number.isFinite(n) ? n : null;
};

const clampPct = function (v) {
  return v == null ? null : Math.max(0, Math.min(100, v));
};

/** 일별 History 한 행에서 POC / H/U / Quality Point(%) 추출. 없으면 null. */
PT.historyRates = function (row) {
  const poc = clampPct(toNum(row && row.RatePoc));
  const qp = poc;

  let hu = null;
  const huSaved = toNum(row && row.HookupPassRate);
  if (huSaved != null && toNum(row && row.HookupTotal) !== 0) {
    hu = clampPct(huSaved);
  } else if (toNum(row && row.HookupTotal) === 0) {
    hu = null;
  }
  return { poc: poc, hu: hu, qp: qp };
};

/** ISO 8601 주차 키 (예: 2026-W45). dayjs 주차 플러그인에 의존하지 않는다. */
PT.weekKey = function (dateStr) {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(String(dateStr || ''));
  if (!m) return '';
  const t = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]));
  const day = t.getUTCDay() || 7;
  t.setUTCDate(t.getUTCDate() + 4 - day);
  const yearStart = Date.UTC(t.getUTCFullYear(), 0, 1);
  const week = Math.ceil(((t.getTime() - yearStart) / 86400000 + 1) / 7);
  return t.getUTCFullYear() + '-W' + String(week).padStart(2, '0');
};

PT.monthKey = function (dateStr) {
  const m = /^(\d{4})-(\d{2})/.exec(String(dateStr || ''));
  return m ? m[1] + '-' + m[2] : '';
};

/**
 * 일별 History → day / week / month 단위. 구간 안의 일별 비율은 평균내고 정수(%)로 반올림한다.
 * 반환: [{ Date, poc, hu, qp }]  (값 없으면 null)
 */
PT.aggregateHistory = function (rows, mode) {
  const sorted = (rows || []).filter(function (r) { return r && r.Date; })
    .slice().sort(function (a, b) { return String(a.Date).localeCompare(String(b.Date)); });
  const keyOf = mode === 'week' ? PT.weekKey : (mode === 'month' ? PT.monthKey : function (d) { return String(d).slice(0, 10); });
  const order = [];
  const groups = {};
  sorted.forEach(function (r) {
    const k = keyOf(r.Date);
    if (!k) return;
    if (!groups[k]) { groups[k] = []; order.push(k); }
    groups[k].push(PT.historyRates(r));
  });
  const avg = function (list, field) {
    const vals = list.map(function (x) { return x[field]; }).filter(function (v) { return v != null; });
    if (!vals.length) return null;
    return Math.round(vals.reduce(function (a, b) { return a + b; }, 0) / vals.length);
  };
  return order.map(function (k) {
    return { Date: k, poc: avg(groups[k], 'poc'), hu: avg(groups[k], 'hu'), qp: avg(groups[k], 'qp') };
  });
};

PT.trendPctAxis = function () {
  return {
    type: 'value', max: 100,
    min: function (v) { return Math.max(0, Math.floor((v.min - 5) / 5) * 5); },
    axisLabel: { formatter: '{value}%' }
  };
};

PT.PLAY = ['#6CB6FF', '#FF9BB8', '#FFD56A', '#B7A6F5'];
PT.LINE_COLOR = { x1: '#6CB6FF', x2: '#FF9BB8', x2_2: '#7ED9A8', x2_m: '#F0B45A' };
PT.lineColor = function (dbName) {
  var key = String(dbName || '').toLowerCase();
  if (PT.isClassicSkin()) return PT.LINE_COLOR[key] || '#0c6e68';
  var idx = { x1: 1, x2: 2, x2_2: 5, x2_m: 6 }[key];
  return idx ? PT.chartColor(idx) : PT.cssToken('--primary-color', '#0c6e68');
};
PT.connectRate = function (row) {
  if (!row) return null;
  if (row.RatePoc != null && row.RatePoc !== '') {
    const saved = Number(row.RatePoc);
    if (!isNaN(saved)) return saved;
  }
  const total = Number(row.TotalPoc);
  const pass = Number(row.PassPoc);
  if (total > 0 && !isNaN(pass)) return pass / total * 100;
  return null;
};
PT.dayUtc = function (iso) {
  const match = String(iso || '').match(/^(\d{4})-(\d{2})-(\d{2})/);
  if (!match) return NaN;
  return Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
};
PT.sliceHistory = function (rows, kind) {
  const dated = (rows || []).filter(function (row) { return row && row.Date; })
    .slice().sort(function (a, b) { return String(a.Date).localeCompare(String(b.Date)); })
    .map(function (row) { return { row: row, time: PT.dayUtc(row.Date) }; })
    .filter(function (item) { return !isNaN(item.time); });
  if (!dated.length) return [];
  const from = new Date(dated[dated.length - 1].time);
  if (kind === 'week') from.setUTCDate(from.getUTCDate() - 6);
  else if (kind === 'year') from.setUTCFullYear(from.getUTCFullYear() - 1);
  else from.setUTCMonth(from.getUTCMonth() - 1);
  const start = from.getTime();
  return dated.filter(function (item) { return item.time >= start; }).map(function (item) { return item.row; });
};
PT.averageRate = function (list) {
  if (!list || !list.length) return null;
  return Math.round(list.reduce(function (a, b) { return a + b; }, 0) / list.length * 10) / 10;
};
PT.groupConnectSeries = function (rows, keyOf) {
  const groups = {};
  const order = [];
  (rows || []).forEach(function (row) {
    const key = keyOf(row);
    if (!key) return;
    if (!groups[key]) { groups[key] = []; order.push(key); }
    const rate = PT.connectRate(row);
    if (rate != null && !isNaN(rate)) groups[key].push(rate);
  });
  return order.map(function (key) {
    return { Date: key, value: PT.averageRate(groups[key]) };
  });
};
PT.connectSeries = function (rows, kind) {
  const sliced = PT.sliceHistory(rows, kind);
  if (kind === 'year') {
    return PT.groupConnectSeries(sliced, function (row) { return String(row.Date || '').slice(0, 7); });
  }
  if (kind === 'month') {
    return PT.groupConnectSeries(sliced, function (row) { return PT.weekKey(row.Date); });
  }
  return sliced.map(function (row) {
    return { Date: row.Date, value: PT.connectRate(row) };
  });
};
PT.censusNumber = function (value) {
  if (value == null || value === '') return '—';
  const n = Number(value);
  return Number.isFinite(n) ? PT.formatNum(n) : '—';
};
PT.censusDeltaText = function (today, yesterday) {
  if (today == null || today === '' || yesterday == null || yesterday === '') return T('census_no_prev');
  const now = Number(today);
  const prev = Number(yesterday);
  if (!Number.isFinite(now) || !Number.isFinite(prev)) return T('census_no_prev');
  const diff = now - prev;
  const sign = diff > 0 ? '+' : '';
  let pct = '';
  if (prev !== 0) {
    const rate = Math.round(diff * 1000 / prev) / 10;
    pct = ' (' + (rate > 0 ? '+' : '') + rate + '%)';
  }
  return sign + PT.formatNum(diff) + pct;
};
PT.previousHistoryRow = function (rows) {
  const list = (rows || []).slice().sort(function (a, b) { return String(a.Date || '').localeCompare(String(b.Date || '')); });
  if (list.length < 2) return null;
  return list[list.length - 2];
};
PT.renderInspectionCensus = function (historyMap) {
  const board = document.getElementById('censusBoard');
  if (!board) return;
  const dbNames = Object.keys(historyMap || {});
  const summaries = (typeof SUMMARY_DATA !== 'undefined' && SUMMARY_DATA) ? SUMMARY_DATA : [];
  board.innerHTML = dbNames.map(function (dbName) {
    const summary = summaries.find(function (s) { return s.DbName === dbName; }) || {};
    const prev = PT.previousHistoryRow(historyMap[dbName]) || {};
    const tagCount = summary.TagCount != null ? summary.TagCount : summary.TotalEquip;
    const pocCount = summary.PocCount != null ? summary.PocCount : summary.TotalPoc;
    const prevTag = prev.TagCount != null ? prev.TagCount : prev.TotalEq;
    const cells = [
      { label: T('census_tag'), value: tagCount, prev: prevTag },
      { label: T('census_nine'), value: summary.NineTagCount, prev: prev.NineTagCount },
      { label: T('census_gcs'), value: summary.GcsTagCount, prev: prev.GcsTagCount },
      { label: T('census_infra'), value: summary.InfraTagCount, prev: prev.InfraTagCount },
      { label: T('census_instance'), value: summary.InstanceCount, prev: prev.InstanceCount },
      { label: T('census_poc'), value: pocCount, prev: prev.TotalPoc }
    ];
    if (summary.Failed) return '';
    return '<div class="census-line">' +
      '<div class="census-line-name">' + PT.getLineName(dbName) + '</div>' +
      '<div class="census-grid">' + cells.map(function (cell) {
        const diff = (cell.value == null || cell.prev == null) ? 0 : (Number(cell.value) - Number(cell.prev));
        const tone = diff > 0 ? ' up' : (diff < 0 ? ' down' : '');
        return '<div class="census-cell"><div class="census-label">' + cell.label + '</div>' +
          '<div class="census-value">' + PT.censusNumber(cell.value) + '</div>' +
          '<div class="census-delta' + tone + '">' + PT.censusDeltaText(cell.value, cell.prev) + '</div></div>';
      }).join('') + '</div></div>';
  }).join('');
};

PT.updateSummaryTrend = function (mode) {
  mode = (mode === 'month' || mode === 'year') ? mode : 'week';
  $('#comp-trend-buttons .btn').removeClass('active');
  $('#comp-trend-buttons .btn[data-mode="' + mode + '"]').addClass('active');

  const historyMap = PT.state.summaryHistory || {};
  const dom = document.getElementById('compLineChart');
  if (!dom) return;
  if (PT.state.compChart) { try { PT.state.compChart.dispose(); } catch (e) { /* ignore */ } }
  const compChart = echarts.init(dom);
  PT.state.compChart = compChart;
  PT.state.charts.push(compChart);

  const dbNames = Object.keys(historyMap);
  const perLine = {};
  const dateSet = {};
  dbNames.forEach(function (db) {
    perLine[db] = PT.connectSeries(historyMap[db], mode);
    perLine[db].forEach(function (point) { dateSet[point.Date] = true; });
  });
  const allDates = Object.keys(dateSet).sort();
  const seriesList = dbNames.map(function (db) {
    const byDate = {};
    perLine[db].forEach(function (point) { byDate[point.Date] = point.value; });
    const color = PT.lineColor(db);
    return {
      name: PT.getLineName(db),
      type: 'line', smooth: true, symbolSize: 7, color: color,
      connectNulls: true,
      lineStyle: { width: 2, color: color },
      itemStyle: { color: color },
      data: allDates.map(function (date) { return byDate[date] != null ? byDate[date] : null; }),
      label: { show: true, position: 'top', formatter: '{c}%', color: PT.chartInk() },
      labelLayout: { hideOverlap: true }
    };
  });

  compChart.setOption({
    tooltip: { trigger: 'axis', valueFormatter: function (v) { return v == null ? '-' : v + '%'; } },
    legend: { bottom: 0, icon: 'roundRect' },
    grid: { left: 8, right: 16, bottom: 28, top: 28, containLabel: true },
    xAxis: { type: 'category', data: allDates, boundaryGap: false, axisLine: { lineStyle: { color: PT.cssToken('--chart-axis', '#d0d5dd') } } },
    yAxis: PT.trendPctAxis(),
    series: seriesList
  });
};

PT.initSummaryCharts = function(historyMap) {
    PT.state.summaryHistory = historyMap || {};
    PT.updateSummaryTrend('week');
    PT.renderInspectionCensus(historyMap);
}

// 파이 차트: 상단 범례와 도넛/바깥 라벨이 겹치지 않도록 범례는 맨 위, 도넛은 아래로 내리고 작게 둔다.
PT.PIE_RADIUS = ['30%', '50%'];
PT.PIE_CENTER = ['50%', '60%'];
PT.pieLegend = function () {
  return { top: 0, left: 'center', type: 'scroll', itemWidth: 12, itemHeight: 10, textStyle: { fontSize: 11 } };
};

PT.initDetailCharts = function(dto, history) {
    // ----------------------------
    // A. Error Type Pie (Left)
    // ----------------------------
    initPieChart('pieChartError', dto.ErrorStats, 'No Error');
    PT.renderTopErrorTrend(dto.ErrorStats, history || [], 'week');

    // H/U No 검증 차트는 #pieChartHookup 이 보고서에 있을 때만 그린다. 기본 화면에서는 주석으로 빠져 있다.
    const hookupDom = document.getElementById('pieChartHookup');
    if (hookupDom && dto.HookupStats && dto.HookupStats.TotalObjects > 0) {
        const hookupData = [
            { value: dto.HookupStats.OK || 0, name: 'OK' },
            { value: dto.HookupStats.MISSING || 0, name: 'MISSING' },
            { value: dto.HookupStats.MISMATCH || 0, name: 'MISMATCH' },
            { value: dto.HookupStats.TAG_ERROR || 0, name: 'TAG_ERROR' },
            { value: dto.HookupStats.DATA_ERROR || 0, name: 'DATA_ERROR' }
        ].filter(d => d.value > 0);
        
        if (hookupData.length > 0) {
            const hookupChart = echarts.init(hookupDom);
            PT.state.charts.push(hookupChart);
            hookupChart.setOption({
                tooltip: { trigger: 'item', formatter: '{b}: {c} ({d}%)' },
                legend: PT.pieLegend(),
                series: [{
                    type: 'pie', radius: PT.PIE_RADIUS, center: PT.PIE_CENTER, avoidLabelOverlap: true,
                    data: hookupData,
                    label: { show: true, formatter: '{b}\n{c} ({d}%)', fontSize: 10 },
                    labelLine: { length: 8, length2: 8 },
                    itemStyle: {
                        color: function(params) {
                            return PT.statusChartColor(params.name);
                        }
                    }
                }]
            });
        }
    } else if (hookupDom) {
        const hookupChart = echarts.init(hookupDom);
        PT.state.charts.push(hookupChart);
        hookupChart.setOption({
            title: { text: 'No Hookup Data', left: 'center', top: 'center', textStyle: { color: PT.chartMuted() } },
            series: []
        });
    }

    // ----------------------------
    // C. Trend Chart (Initial: Daily)
    // ----------------------------
    PT.updateTrend('week');
    PT.showErrorTrendForType('ALL', history || []);
    
    /*
    const errorMap = dto.ErrorStats || {};
    const pieData = Object.keys(errorMap).map(k => ({ value: errorMap[k], name: k }));
    
    const pieChart = echarts.init(document.getElementById('pieChart'));
    PT.state.charts.push(pieChart);
    pieChart.setOption({
        tooltip: { trigger: 'item', formatter: '{b}: {c} ({d}%)' },
        legend: { top: '5%', left: 'center', type: 'scroll' },
        series: [{
            type: 'pie', radius: ['40%', '65%'], center: ['50%', '60%'],
            data: pieData.length ? pieData : [{value:0, name:'No Error'}],
            label: { show: true, formatter: '{b}\n{c} ({d}%)', fontSize: 10 }
        }]
    });
    // Drill-down: Search text in Table (MainIssues 컬럼 검??
    pieChart.on('click', (params) => {
        if (PT.state.dataTableInstance) {
            PT.state.dataTableInstance.search(params.name).draw();
            if (typeof PT.scrollToNode === 'function') PT.scrollToNode('#mainTable');
        }
    });
  */
            PT.state.detailEquipments = dto.Equipments || [];
    (PT.state.detailEquipments).forEach(function (e) { e.FabProcess = PT.fabProcessOf(e); });
    PT.renderProcessChart(PT.state.detailEquipments, PT.state.processMode || 'top');
    PT.renderPlacementYearChart(dto);
    $('#process-mode').off('click').on('click', 'button', function () {
        $('#process-mode button').removeClass('active');
        $(this).addClass('active');
        PT.state.fabPick = '';
        PT.renderProcessChart(PT.state.detailEquipments, $(this).data('mode'));
        if (PT.state.dataTableInstance) PT.state.dataTableInstance.draw();
    });
  /*
    // ----------------------------
    // C. Line Chart (Trend - [Fix 2] Issue Count Added)
    // ----------------------------
    const lineChart = echarts.init(document.getElementById('lineChart'));
    PT.state.charts.push(lineChart);
    const dates = history.map(d => d.Date);
    const ratePocs = history.map(d => d.RatePoc);
    const issueCounts = history.map(d => d.IssuePocCount || 0); // [New]

    lineChart.setOption({
        tooltip: { trigger: 'axis' },
        legend: { bottom: 0 },
        xAxis: { type: 'category', data: history.map(d => d.Date) },
        yAxis: [{ type: 'value', name: 'Pass Rate (%)', max: 100 }, { type: 'value', name: 'Error Count' }],
        series: [
            { 
                name: T('card_poc_pass_rate'), type: 'line', color: '#0071e3',
                data: history.map(d => d.RatePoc),
                label: { show: true, formatter: '{c}%' } // Label
            },
            {
                name: T('lbl_issue_poc'), type: 'line', yAxisIndex: 1, color: '#f72585',
                data: history.map(d => d.IssuePocCount || 0),
                label: { show: true, formatter: (p) => PT.formatNum(p.value) }, // Label + Comma
                lineStyle: { type: 'dashed' }
            }
        ]
    });
  */
}

// Pie Chart Helper (Reusable)
PT.initPieChart = function(domId, dataMap, emptyLabel) {
    const map = dataMap || {};
    const ranked = Object.keys(map).map(function (name) {
        return { value: Number(map[name]) || 0, name: String(name).trim() };
    }).filter(function (item) { return item.name && item.name !== '+' && item.value > 0; })
      .sort(function (a, b) { return b.value - a.value; });
    const top = ranked.slice(0, 3);
    const rest = ranked.slice(3).reduce(function (sum, item) { return sum + item.value; }, 0);
    const data = top.map(function (item) {
        return { value: item.value, name: item.name, label: { show: true }, labelLine: { show: true } };
    });
    if (rest > 0) data.push({ value: rest, name: T('pie_other'), label: { show: false }, labelLine: { show: false } });
    const chart = echarts.init(document.getElementById(domId));
    PT.state.charts.push(chart);
    chart.setOption({
        color: PT.playPalette(),
        tooltip: {
            trigger: 'item',
            formatter: function (p) {
                const pct = p.percent != null ? Math.round(p.percent) : 0;
                return p.name + ': ' + pct + '%(' + PT.formatCompactCount(p.value) + ')';
            }
        },
        legend: {
            orient: 'vertical', right: 8, top: 'middle', type: 'scroll', selectedMode: true,
            itemWidth: 12, itemHeight: 12, textStyle: { fontSize: 12, color: PT.chartInk() }
        },
        series: [{
            type: 'pie', radius: ['48%', '76%'], center: ['36%', '50%'], avoidLabelOverlap: true,
            data: data.length ? data : [{ value: 0, name: emptyLabel, label: { show: false } }],
            label: {
                formatter: function (p) {
                    const pct = p.percent != null ? Math.round(p.percent) : 0;
                    return p.name + '\n' + pct + '%(' + PT.formatCompactCount(p.value) + ')';
                },
                fontSize: 12, color: PT.chartInk()
            },
            labelLine: { length: 10, length2: 8 }
        }]
    });

    // Drill-down: Error pie filters grid via action module
    chart.off('click');
    chart.on('click', function (params) {
        if (!params || !params.name || params.name === T('pie_other')) return;
        if (domId === 'pieChartError') {
            if (typeof PT.filterGridByIssue === 'function') PT.filterGridByIssue(params.name);
            if (typeof PT.showErrorTrendForType === 'function') {
                PT.showErrorTrendForType(params.name, window.currentHistory || []);
            }
            return;
        }
        if (PT.state.dataTableInstance) {
            PT.state.dataTableInstance.search(params.name).draw();
            if (typeof PT.scrollToNode === 'function') PT.scrollToNode('#mainTable');
        }
    });
}

// Trend Chart Update Logic (Daily / Weekly / Monthly)
PT.updateTrend = function(mode) {
    mode = (mode === 'month' || mode === 'year') ? mode : 'week';
    $('#trend-buttons .btn').removeClass('active');
    $('#trend-buttons .btn[data-mode="' + mode + '"]').addClass('active');
    const points = PT.connectSeries(window.currentHistory || [], mode);
    PT.renderTrendChart(points.map(function (point) { return { Date: point.Date, poc: point.value }; }));
};

PT.groupByTime = function(data, unit) {
    return PT.aggregateHistory(data, unit);
};

PT.FAB_PROCESSES = ['PHOTO', 'ETCH', 'DIFF', 'CVD', 'METAL', 'CMP', 'IMP', 'CLN', 'MI'];

PT.fabProcessOf = function (eq) {
    const alias = {
        PHOTO: 'PHOTO', PHO: 'PHOTO',
        ETCH: 'ETCH',
        DIFF: 'DIFF',
        CVD: 'CVD',
        METAL: 'METAL',
        CMP: 'CMP',
        IMP: 'IMP', IMPLANT: 'IMP',
        CLN: 'CLN', CLEAN: 'CLN',
        MI: 'MI', METRO: 'MI'
    };
    const proc = String((eq && eq.Process) || '').trim().toUpperCase();
    if (alias[proc]) return alias[proc];
    const tag = String((eq && (eq.Tag || eq.MainName)) || '').toUpperCase();
    const keys = ['PHOTO', 'ETCH', 'DIFF', 'CVD', 'METAL', 'CMP', 'CLEAN', 'CLN', 'IMPLANT', 'IMP', 'METRO'];
    for (let i = 0; i < keys.length; i++) {
        if (tag.indexOf(keys[i]) >= 0) return alias[keys[i]] || keys[i];
    }
    const letter = { D: 'DIFF', E: 'ETCH', I: 'IMP', S: 'METAL', T: 'CVD', M: 'MI', W: 'CLN', P: 'PHOTO', C: 'CMP' };
    return letter[tag.charAt(0)] || '';
};

PT.renderProcessChart = function (equipments, mode) {
    mode = mode === 'nine' ? 'nine' : (mode === 'all' ? 'all' : 'top');
    PT.state.processMode = mode;
    const list = equipments || [];
    const nine = mode === 'nine';
    const source = nine ? list.filter(function (e) { return PT.FAB_PROCESSES.indexOf(e.FabProcess) >= 0; }) : list;
    const procStats = {};
    source.forEach(function (e) {
        const k = nine ? e.FabProcess : (e.Process || '-');
        const a = procStats[k] || (procStats[k] = { total: 0, fail: 0, totalPoc: 0, failPoc: 0 });
        a.total++;
        if (e.Result === 'FAIL') a.fail++;
        a.totalPoc += Number(e.TotalPoc) || 0;
        a.failPoc += Number(e.FailPoc) || 0;
    });
    const failRateOf = function (k) {
        const d = procStats[k];
        return d && d.totalPoc > 0 ? d.failPoc / d.totalPoc * 100 : 0;
    };
    let categories = nine
        ? PT.FAB_PROCESSES.slice()
        : Object.keys(procStats).sort(function (a, b) {
            const failDelta = ((procStats[b].failPoc || 0) - (procStats[a].failPoc || 0));
            return failDelta || (failRateOf(b) - failRateOf(a)) || ((procStats[b].totalPoc || 0) - (procStats[a].totalPoc || 0));
        });
    if (mode === 'top') categories = categories.slice(0, 3);
    categories.forEach(function (k) {
        if (!procStats[k]) procStats[k] = { total: 0, fail: 0, totalPoc: 0, failPoc: 0 };
    });

    const dark = PT.isDark();
    const nameFail = T('proc_connect_fail');
    const nameRate = T('proc_fail_rate');
    const rateColor = PT.isClassicSkin() ? '#7A6FF0' : PT.cssToken('--accent-color', '#7A6FF0');
    const countLabelColor = PT.isClassicSkin() ? (dark ? '#e5e5ea' : '#343a40') : PT.chartInk();
    const dom = document.getElementById('barChart');
    if (!dom) return;
    if (PT.state.processChart) {
        try { PT.state.processChart.dispose(); } catch (e) { /* ignore */ }
    }
    const barChart = echarts.init(dom);
    PT.state.processChart = barChart;
    PT.state.charts.push(barChart);
    barChart.setOption({
        tooltip: {
            trigger: 'axis', axisPointer: { type: 'shadow' },
            formatter: function (params) {
                const key = categories[params[0].dataIndex];
                const d = procStats[key] || { failPoc: 0, totalPoc: 0 };
                return '<strong>' + key + '</strong><br/>' +
                    nameFail + ': <b>' + PT.formatNum(d.failPoc || 0) + '</b><br/>' +
                    nameRate + ': <b>' + Math.round(failRateOf(key)) + '%</b>';
            }
        },
        legend: { bottom: 0, textStyle: { color: PT.chartInk() } },
        grid: { left: '3%', right: '4%', bottom: '14%', top: '12%', containLabel: true },
        xAxis: { type: 'category', data: categories, axisLabel: { interval: 0, rotate: categories.length > 6 ? 30 : 0, color: PT.chartMuted() } },
        yAxis: [
            { type: 'value', minInterval: 1, splitLine: { lineStyle: { color: PT.cssToken('--chart-grid', 'rgba(60,60,67,0.12)') } } },
            { type: 'value', min: 0, max: 100, splitLine: { show: false }, axisLabel: { formatter: '{value}%' } }
        ],
        series: [
            {
                name: nameFail, type: 'bar', color: PT.isClassicSkin() ? '#FF9BB8' : PT.chartColor(2), barMaxWidth: 36,
                data: categories.map(function (k) { return procStats[k].failPoc || 0; }),
                label: { show: true, position: 'top', color: countLabelColor, fontWeight: 'bold', fontSize: 11, formatter: function (p) { return PT.formatNum(p.value); } }
            },
            {
                name: nameRate, type: 'line', yAxisIndex: 1, color: rateColor,
                symbol: 'circle', symbolSize: 9, z: 10,
                lineStyle: { width: 2, type: 'dashed' },
                itemStyle: { color: rateColor, borderColor: PT.cssToken('--card-bg', dark ? '#1c1c1e' : '#ffffff'), borderWidth: 2 },
                data: categories.map(function (k) { return Math.round(failRateOf(k)); }),
                label: {
                    show: true, position: 'top', offset: [0, -6], formatter: '{c}%', fontWeight: 'bold', fontSize: 12,
                    color: PT.isClassicSkin() ? (dark ? '#f5f5f7' : rateColor) : PT.chartInk(),
                    backgroundColor: PT.isClassicSkin()
                        ? (dark ? 'rgba(28,28,30,0.82)' : 'rgba(12,110,104,0.12)')
                        : PT.cssToken('--info-bg', 'rgba(12,110,104,0.12)'),
                    borderRadius: 4, padding: [2, 6]
                }
            }
        ]
    });
    barChart.off('click');
    barChart.on('click', function (params) {
        const searchKey = categories[params.dataIndex] || params.name;
        if (!PT.state.dataTableInstance) return;
        if (nine) {
            PT.state.fabPick = PT.state.fabPick === searchKey ? '' : searchKey;
            PT.state.dataTableInstance.search('').draw();
        } else {
            PT.state.fabPick = '';
            PT.state.dataTableInstance.search(searchKey).draw();
        }
        if (typeof PT.scrollToNode === 'function') PT.scrollToNode('#mainTable');
    });
};

PT.normalizeErrorStats = function (stats) {
    const out = {};
    Object.keys(stats || {}).forEach(function (key) {
        const name = String(key || '').replace(/\s+/g, ' ').trim();
        if (!name || name === '+') return;
        out[name] = (out[name] || 0) + (Number(stats[key]) || 0);
    });
    return out;
};

PT.formatCompactCount = function (value) {
    const number = Number(value) || 0;
    if (Math.abs(number) < 1000) return PT.formatNum(number);
    const compact = Math.round(number / 100) / 10;
    return PT.formatNum(compact).replace(/\.0$/, '') + 'k';
};

PT.errorWindow = function (datedRows, latestTime, kind) {
    const from = new Date(latestTime);
    if (kind === 'week') {
        from.setHours(0, 0, 0, 0);
        from.setDate(from.getDate() - 6);
    } else {
        const latestDate = new Date(latestTime);
        const latestDay = latestDate.getDate();
        from.setDate(1);
        from.setMonth(from.getMonth() - 1);
        const lastDay = new Date(from.getFullYear(), from.getMonth() + 1, 0).getDate();
        from.setDate(Math.min(latestDay, lastDay));
        from.setHours(0, 0, 0, 0);
    }
    return datedRows.filter(function (item) { return item.time >= from.getTime(); });
};

PT.renderTopErrorTrend = function(errorStats, history, range) {
    const dom = document.getElementById('errorTopTrend');
    if (!dom) return;
    range = range === 'month' ? 'month' : 'week';
    PT.state.errorTopArgs = { errorStats: errorStats, history: history || [], range: range };
    const current = PT.normalizeErrorStats(errorStats);
    const ranked = Object.keys(current).map(function (name) {
        return { name: name, value: current[name] };
    }).filter(function (item) { return item.value > 0; })
      .sort(function (a, b) { return b.value - a.value; })
      .slice(0, 2);
    const datedRows = (history || []).filter(function (row) { return row && row.Date; })
      .slice().sort(function (a, b) { return String(a.Date).localeCompare(String(b.Date)); })
      .map(function (row) { return { row: row, time: Date.parse(String(row.Date)) }; })
      .filter(function (item) { return !isNaN(item.time); });
    let axisItems = datedRows;
    let weekStart = 0;
    if (datedRows.length) {
        const latestTime = Math.max.apply(null, datedRows.map(function (item) { return item.time; }));
        const monthItems = PT.errorWindow(datedRows, latestTime, 'month');
        const weekItems = PT.errorWindow(datedRows, latestTime, 'week');
        weekStart = weekItems.length ? weekItems[0].time : latestTime;
        axisItems = range === 'month' ? monthItems : weekItems;
    }
    let rows = axisItems.map(function (item) { return item.row; });
    if (!rows.length) rows = [{ Date: 'today', ErrorTypeStats: current }];
    let gapDays = 0;
    const seriesStats = rows.map(function (row, rowIndex) {
        const normalized = PT.normalizeErrorStats(row.ErrorTypeStats);
        const hasType = Object.keys(normalized).length > 0;
        if (!hasType && rowIndex === rows.length - 1 && Object.keys(current).length > 0)
            return current;
        if (!hasType) gapDays++;
        return hasType ? normalized : null;
    });
    const hint = document.getElementById('errorTopHint');
    if (hint) {
        if (!ranked.length) hint.textContent = T('chart_error_top_empty');
        else if (gapDays > 0) hint.textContent = T('chart_error_top_gap');
        else hint.textContent = '';
    }
    const colors = PT.isClassicSkin() ? ['#FF9BB8', '#6CB6FF'] : [PT.chartColor(2), PT.chartColor(1)];
    const valueOf = function (stats, name) {
        if (!stats) return null;
        const value = stats[name];
        return value == null ? 0 : (Number(value) || 0);
    };
    const series = [];
    ranked.forEach(function (item, index) {
        const values = seriesStats.map(function (stats) { return valueOf(stats, item.name); });
        if (range === 'month') {
            series.push({
                name: item.name + '\u200b',
                type: 'line',
                smooth: true,
                symbol: 'none',
                connectNulls: false,
                color: colors[index],
                lineStyle: { width: 1.5, type: 'dashed', opacity: 0.85 },
                data: values
            });
        }
        series.push({
            name: item.name,
            type: 'line',
            smooth: true,
            symbol: 'circle',
            symbolSize: 8,
            connectNulls: false,
            color: colors[index],
            z: 3,
            label: { show: true, fontSize: 11, formatter: function (p) { return p.value == null ? '' : PT.formatCompactCount(p.value); } },
            data: values.map(function (value, rowIndex) {
                if (range !== 'month') return value;
                const itemTime = axisItems[rowIndex] ? axisItems[rowIndex].time : weekStart;
                return itemTime >= weekStart ? value : null;
            })
        });
    });
    if (PT.state.errorTopTrend) {
        try { PT.state.errorTopTrend.dispose(); } catch (e) { /* ignore */ }
    }
    const chart = echarts.init(dom);
    PT.state.errorTopTrend = chart;
    PT.state.charts.push(chart);
    chart.setOption({
        title: ranked.length ? { show: false } : { text: T('chart_error_top_empty'), left: 'center', top: 'middle', textStyle: { color: PT.chartMuted(), fontSize: 13, fontWeight: 'normal' } },
        tooltip: { trigger: 'axis' },
        legend: { top: 0, left: 'center', type: 'scroll', data: ranked.map(function (item) { return item.name; }), itemWidth: 12, itemHeight: 10, textStyle: { fontSize: 11 } },
        grid: { left: 4, right: 8, bottom: 4, top: 22, containLabel: true },
        xAxis: { type: 'category', data: rows.map(function (row) { return row.Date; }) },
        yAxis: { type: 'value', minInterval: 1, axisLabel: { formatter: PT.formatCompactCount } },
        series: series
    });
};

PT.renderSparkline = function (el, values, dropped, color) {
    if (!el || typeof echarts === 'undefined') return;
    PT.state.sparks = PT.state.sparks || [];
    PT.state.sparks = PT.state.sparks.filter(function (item) { return item.el !== el; });
    PT.state.sparks.push({ el: el, values: values, dropped: dropped, color: color });
    const stroke = dropped
        ? (PT.isClassicSkin() ? '#FF9BB8' : PT.cssToken('--danger-color', '#FF9BB8'))
        : (color || (PT.isClassicSkin() ? '#6CB6FF' : PT.chartColor(1)));
    const chart = echarts.init(el);
    PT.state.charts.push(chart);
    chart.setOption({
        animation: false,
        grid: { left: 2, right: 2, top: 6, bottom: 2 },
        xAxis: { type: 'category', show: false, data: values.map(function (_, index) { return index; }) },
        yAxis: { type: 'value', show: false, scale: true },
        series: [{
            type: 'line',
            data: values,
            symbol: 'none',
            smooth: true,
            lineStyle: { width: 2, color: stroke },
            areaStyle: { opacity: 0.12, color: stroke }
        }]
    });
};

PT.showErrorTrendForType = function(issueType, history) {
    const dom = document.getElementById('errorTrendChart');
    const table = document.getElementById('errorTrendTable');
    const hint = document.getElementById('errorTrendHint');
    if (!dom || !table) return;

    const rows = (history || []).slice().sort(function (a, b) {
        return String(a.Date || '').localeCompare(String(b.Date || ''));
    });
    const key = issueType || 'ALL';
    const hasTypedSeries = rows.some(function (r) {
        return r && r.ErrorTypeStats && typeof r.ErrorTypeStats === 'object';
    });
    const values = rows.map(function (r) {
        if (key === 'ALL') return Number(r.IssuePocCount) || 0;
        if (r && r.ErrorTypeStats && r.ErrorTypeStats[key] != null) {
            return Number(r.ErrorTypeStats[key]) || 0;
        }
        return 0;
    });

    if (hint) {
        if (key !== 'ALL' && !hasTypedSeries) hint.textContent = T('chart_error_trend_fallback');
        else hint.textContent = T('chart_error_trend_hint');
    }

    if (PT.state.errorTrendChart) {
        try { PT.state.errorTrendChart.dispose(); } catch (e) { /* ignore */ }
    }
    const chart = echarts.init(dom);
    PT.state.errorTrendChart = chart;
    PT.state.charts.push(chart);
    chart.setOption({
        tooltip: { trigger: 'axis' },
        grid: { left: '3%', right: '4%', bottom: '10%', top: '8%', containLabel: true },
        xAxis: { type: 'category', data: rows.map(function (r) { return r.Date; }) },
        yAxis: { type: 'value', name: 'Count' },
        series: [{
            name: key === 'ALL' ? T('lbl_issue_poc') : key,
            type: 'line',
            smooth: true,
            symbol: 'circle',
            symbolSize: 7,
            color: PT.isClassicSkin() ? '#FF9BB8' : PT.chartColor(2),
            data: values,
            areaStyle: { opacity: 0.08 },
            label: { show: true, formatter: function (p) { return PT.formatNum(p.value); } }
        }]
    });

    const latest = values.length ? values[values.length - 1] : 0;
    const prev = values.length > 1 ? values[values.length - 2] : null;
    const delta = prev == null ? null : (latest - prev);
    const trendCls = delta == null ? 'text-muted' : (delta < 0 ? 'text-success' : (delta > 0 ? 'text-danger' : 'text-muted'));
    const trendText = delta == null
        ? '—'
        : ((delta > 0 ? '+' : '') + PT.formatNum(delta));

    const title = key === 'ALL' ? T('chart_error_trend_all') : key;
    table.innerHTML =
        '<thead class="table-light"><tr>' +
        '<th>' + T('chart_error_trend_case') + '</th>' +
        '<th class="text-end">' + T('chart_error_trend_prev') + '</th>' +
        '<th class="text-end">' + T('chart_error_trend_today') + '</th>' +
        '<th class="text-end">' + T('chart_error_trend_delta') + '</th>' +
        '</tr></thead>' +
        '<tbody><tr>' +
        '<td class="fw-semibold">' + $('<div>').text(title).html() + '</td>' +
        '<td class="text-end">' + (prev == null ? '—' : PT.formatNum(prev)) + '</td>' +
        '<td class="text-end">' + PT.formatNum(latest) + '</td>' +
        '<td class="text-end ' + trendCls + ' fw-semibold">' + trendText + '</td>' +
        '</tr></tbody>';
}

PT.renderTrendChart = function(data) {
    const dom = document.getElementById('lineChart');
    if (PT.state.lineChartInstance) PT.state.lineChartInstance.dispose();
    PT.state.lineChartInstance = echarts.init(dom);
    PT.state.charts.push(PT.state.lineChartInstance);

    const fmt = function (v) { return v == null ? '-' : v + '%'; };
    PT.state.lineChartInstance.setOption({
        tooltip: { trigger: 'axis', valueFormatter: fmt },
        legend: { bottom: 0 },
        grid: { left: 8, right: 16, bottom: 28, top: 28, containLabel: true },
        xAxis: { type: 'category', data: data.map(d => d.Date) },
        yAxis: PT.trendPctAxis(),
        series: [
            {
                name: T('label_quality_point'), type: 'line', data: data.map(function (d) { return d.poc; }),
                smooth: true, connectNulls: true, color: PT.isClassicSkin() ? '#6CB6FF' : PT.chartColor(1), symbol: 'circle', symbolSize: 7,
                lineStyle: { width: 2, color: PT.isClassicSkin() ? '#6CB6FF' : PT.chartColor(1) },
                label: { show: true, formatter: '{c}%', position: 'top', color: PT.chartInk() },
                labelLayout: { hideOverlap: true }
            }
        ]
    });
}

  window.updateTrend = PT.updateTrend;
  window.initSummaryCharts = PT.initSummaryCharts;
PT.renderPlacementYearChart = function (dto) {
    const dom = document.getElementById('placementYearChart');
    if (!dom) return;
    PT.state.placementDto = dto;
    const rows = (dto && dto.PlacementYears) ? dto.PlacementYears : [];
    const chart = echarts.init(dom);
    PT.state.charts.push(chart);
    if (!rows.length) {
        chart.setOption({
            title: { text: T('chart_placement_empty'), left: 'center', top: 'middle', textStyle: { color: PT.chartMuted(), fontSize: 13, fontWeight: 'normal' } }
        });
        return;
    }
    const err1 = (dto && dto.PlacementError1) || T('exec_top');
    const err2 = (dto && dto.PlacementError2) || '';
    const ink = PT.chartInk();
    const muted = PT.chartMuted();
    const series = [
        {
            name: err1, type: 'line', color: PT.isClassicSkin() ? '#e07a5f' : PT.chartColor(2), symbolSize: 8,
            data: rows.map(function (row) { return Number(row.Error1SharePct) || 0; }),
            label: { show: true, position: 'top', color: ink, formatter: '{c}%' }
        }
    ];
    if (err2) {
        series.push({
            name: err2, type: 'line', color: PT.isClassicSkin() ? '#3d8bfd' : PT.chartColor(1), symbolSize: 8,
            data: rows.map(function (row) { return Number(row.Error2SharePct) || 0; }),
            label: { show: true, position: 'bottom', color: ink, formatter: '{c}%' }
        });
    }
    chart.setOption({
        tooltip: {
            trigger: 'axis',
            formatter: function (params) {
                const row = rows[params[0].dataIndex] || {};
                let html = '<strong>' + (row.Year || '') + '</strong>';
                html += '<br/>' + err1 + ': <b>' + (row.Error1SharePct || 0) + '%</b>';
                if (err2) html += '<br/>' + err2 + ': <b>' + (row.Error2SharePct || 0) + '%</b>';
                return html;
            }
        },
        legend: { bottom: 0, textStyle: { color: ink } },
        grid: { left: 12, right: 16, bottom: 36, top: 28, containLabel: true },
        xAxis: { type: 'category', data: rows.map(function (row) { return row.Year; }), axisLabel: { color: muted } },
        yAxis: { type: 'value', min: 0, axisLabel: { color: muted, formatter: '{value}%' }, splitLine: { lineStyle: { color: PT.cssToken('--chart-grid', PT.isDark() ? 'rgba(255,255,255,0.08)' : 'rgba(60,60,67,0.12)') } } },
        series: series
    });
};

PT.disposeChartDom = function (target) {
    var el = typeof target === 'string' ? document.getElementById(target) : target;
    if (!el || typeof echarts === 'undefined' || typeof echarts.getInstanceByDom !== 'function') return;
    var inst = echarts.getInstanceByDom(el);
    if (inst) {
        try { inst.dispose(); } catch (e) { /* ignore */ }
    }
};

PT.refreshChartTheme = function () {
    if (typeof echarts === 'undefined') return;
    var sparks = (PT.state.sparks || []).slice();
    sparks.forEach(function (item) {
        if (!item || !item.el) return;
        PT.disposeChartDom(item.el);
        var sparkColor = item.color;
        if (!item.dropped) {
            var sparkId = item.el.id || '';
            if (sparkId.indexOf('spark-') === 0) sparkColor = PT.lineColor(sparkId.slice(6));
            else sparkColor = PT.lineColor('x1');
        }
        PT.renderSparkline(item.el, item.values, item.dropped, sparkColor);
    });
    if (document.getElementById('compLineChart') && PT.state.summaryHistory) {
        var summaryMode = ($('#comp-trend-buttons .btn.active').data('mode')) || 'week';
        PT.disposeChartDom('compLineChart');
        PT.updateSummaryTrend(summaryMode);
    }
    if (document.getElementById('pieChartError') && typeof REPORT_DATA !== 'undefined') {
        PT.disposeChartDom('pieChartError');
        PT.initPieChart('pieChartError', REPORT_DATA.ErrorStats, 'No Error');
    }
    if (document.getElementById('errorTopTrend') && PT.state.errorTopArgs) {
        var range = ($('#error-top-range .btn.active').data('range')) || PT.state.errorTopArgs.range || 'week';
        PT.disposeChartDom('errorTopTrend');
        PT.renderTopErrorTrend(PT.state.errorTopArgs.errorStats, PT.state.errorTopArgs.history, range);
    }
    if (document.getElementById('lineChart') && window.currentHistory) {
        var trendMode = ($('#trend-buttons .btn.active').data('mode')) || 'week';
        PT.disposeChartDom('lineChart');
        PT.updateTrend(trendMode);
    }
    if (document.getElementById('barChart') && PT.state.detailEquipments) {
        PT.renderProcessChart(PT.state.detailEquipments, PT.state.processMode || 'top');
    }
    if (document.getElementById('placementYearChart') && PT.state.placementDto) {
        PT.disposeChartDom('placementYearChart');
        PT.renderPlacementYearChart(PT.state.placementDto);
    }
    if (document.getElementById('errorTrendChart') && window.currentHistory) {
        PT.showErrorTrendForType('ALL', window.currentHistory);
    }
    document.querySelectorAll('.qp-spark, [id^="qp-spark"]').forEach(function (el) {
        var inst = echarts.getInstanceByDom ? echarts.getInstanceByDom(el) : null;
        if (!inst) return;
        var opt = inst.getOption() || {};
        var series = (opt.series && opt.series[0]) || {};
        var data = series.data || [];
        if (el.id && data.length) {
            PT.disposeChartDom(el);
            PT.renderQpSparkline(el.id, data);
        }
    });
    if (typeof PT.refreshAdminCharts === 'function') PT.refreshAdminCharts();
    PT.state.charts = (PT.state.charts || []).filter(function (chart) {
        return chart && !(chart.isDisposed && chart.isDisposed());
    });
    (PT.state.charts || []).forEach(function (chart) {
        if (chart && !chart.isDisposed()) chart.resize();
    });
};

  window.initDetailCharts = PT.initDetailCharts;
  window.initPieChart = PT.initPieChart;
  window.groupByTime = PT.groupByTime;
  window.renderTrendChart = PT.renderTrendChart;
})(window.PocTrace);