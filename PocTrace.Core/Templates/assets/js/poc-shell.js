'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    var FAV_KEY = 'poc_fav_modules';
    var RECENT_KEY = 'poc_recent_modules';
    var PERIOD_KEY = 'poc_filter_period';
    var FILTER_KEY = 'poc_filter_result';
    var LINE_KEY = 'poc_filter_line';
    var PERIODS = { week: 1, month: 1, year: 1 };
    var RESULTS = { FAIL: 1, ALL: 1, PASS: 1, HU: 1 };

    function t(key, fallback) {
        if (typeof window.T === 'function') {
            var text = window.T(key);
            if (text && text !== key) return text;
        }
        return fallback || key;
    }

    function queryMap() {
        var map = {};
        var raw = (location.search || '').replace(/^\?/, '');
        if (!raw) return map;
        raw.split('&').forEach(function (pair) {
            if (!pair) return;
            var cut = pair.indexOf('=');
            var key = decodeURIComponent(cut < 0 ? pair : pair.slice(0, cut));
            var value = decodeURIComponent(cut < 0 ? '' : pair.slice(cut + 1).replace(/\+/g, ' '));
            map[key] = value;
        });
        return map;
    }

    function readStore(key) {
        try { return localStorage.getItem(key) || ''; } catch (e) { return ''; }
    }

    function writeStore(key, value) {
        try { localStorage.setItem(key, value); return true; } catch (e) { return false; }
    }

    function readList(key) {
        try {
            var raw = localStorage.getItem(key);
            var list = raw ? JSON.parse(raw) : [];
            return Array.isArray(list) ? list : [];
        } catch (e) { return []; }
    }

    function writeList(key, list) {
        try { localStorage.setItem(key, JSON.stringify(list || [])); } catch (e) {}
    }

    function pageName() {
        var path = (location.pathname || location.href || '').split('?')[0].split('#')[0];
        var parts = path.split(/[/\\]/);
        return (parts[parts.length - 1] || 'index.html').toLowerCase();
    }

    function currentMod() {
        return PT.modules ? PT.modules.byId(PT.modules.currentId()) : null;
    }

    function pick(queryVal, storeVal, allowed, fallback) {
        if (queryVal && (!allowed || allowed[queryVal])) return queryVal;
        if (storeVal && (!allowed || allowed[storeVal])) return storeVal;
        return fallback;
    }

    PT.filters = {
        query: queryMap,
        period: function () {
            var q = queryMap();
            return pick(q.period, readStore(PERIOD_KEY), PERIODS, 'week');
        },
        result: function () {
            var q = queryMap();
            return pick(q.filter, readStore(FILTER_KEY), RESULTS, '');
        },
        line: function () {
            var q = queryMap();
            if (q.line) return q.line;
            if (PT.modules && PT.modules.currentLine()) return PT.modules.currentLine();
            return readStore(LINE_KEY);
        },
        savePeriod: function (mode) {
            if (PERIODS[mode]) writeStore(PERIOD_KEY, mode);
        },
        saveResult: function (mode) {
            if (RESULTS[mode]) writeStore(FILTER_KEY, mode);
        },
        saveLine: function (line) {
            if (line) writeStore(LINE_KEY, line);
        },
        persistFromUrl: function () {
            var q = queryMap();
            if (PERIODS[q.period]) writeStore(PERIOD_KEY, q.period);
            if (RESULTS[q.filter]) writeStore(FILTER_KEY, q.filter);
            if (q.line) writeStore(LINE_KEY, q.line);
            var line = PT.modules && PT.modules.currentLine();
            if (line) writeStore(LINE_KEY, line);
        }
    };

    function appendParams(url, extra) {
        if (!url || /^(https?:|mailto:|data:|blob:|javascript:)/i.test(url)) return url;
        if (/\.(xlsx|xls|csv|json|js)(\?|#|$)/i.test(url)) return url;
        var hash = '';
        var base = url;
        var hashAt = url.indexOf('#');
        if (hashAt >= 0) { hash = url.slice(hashAt); base = url.slice(0, hashAt); }
        var queryAt = base.indexOf('?');
        var path = queryAt >= 0 ? base.slice(0, queryAt) : base;
        var params = {};
        if (queryAt >= 0) {
            base.slice(queryAt + 1).split('&').forEach(function (pair) {
                if (!pair) return;
                var cut = pair.indexOf('=');
                var key = decodeURIComponent(cut < 0 ? pair : pair.slice(0, cut));
                params[key] = cut < 0 ? '' : pair.slice(cut + 1);
            });
        }
        Object.keys(extra || {}).forEach(function (key) {
            if (extra[key] == null || extra[key] === '') return;
            if (params[key] == null) params[key] = extra[key];
        });
        var parts = [];
        Object.keys(params).forEach(function (key) {
            parts.push(encodeURIComponent(key) + '=' + encodeURIComponent(params[key]));
        });
        var next = path + (parts.length ? ('?' + parts.join('&')) : '') + hash;
        if (window.PocTracePrefs && typeof PocTracePrefs.href === 'function')
            return PocTracePrefs.href(next);
        return next;
    }

    function targetSupports(path, feature) {
        if (!PT.modules || typeof PT.modules.pageModule !== 'function') return false;
        var mod = PT.modules.pageModule(path);
        return !!(mod && PT.modules.hasFeature(mod, feature));
    }

    PT.shell = {
        mount: function () {
            this.persistFilters();
            this.mountNavState();
            this.mountInspectionMenu();
            this.mountSettings();
            this.mountResponsiveNav();
            this.guardUnknownModule();
            this.syncLineRail();
            this.paintCrumb();
            this.bindGlobalClose();
        },
        persistFilters: function () {
            if (PT.filters) PT.filters.persistFromUrl();
        },
        afterRender: function () {
            this.applySavedFilters();
            this.paintToolbar();
            this.paintCrumb();
            this.paintFooter();
            this.syncLineRail();
            this.decorateLinks();
            this.recordRecent();
        },
        moduleHref: function (mod) {
            var line = PT.filters ? PT.filters.line() : '';
            var href = PT.modules.href(mod, line);
            var extra = {};
            if (PT.modules.hasFeature(mod, 'period') && PT.filters.period() !== 'week')
                extra.period = PT.filters.period();
            if (PT.modules.hasFeature(mod, 'filter') && PT.filters.result() && /^(report_|connectivity_)/.test(href))
                extra.filter = PT.filters.result();
            return appendParams(href, extra);
        },
        mountNavState: function () {
            var page = pageName();
            var id = PT.modules.currentId();
            var overview = document.querySelector('#main-nav a[href="index.html"], #main-nav a[href^="index.html"]');
            var inspect = document.getElementById('inspect-toggle');
            var current = document.getElementById('inspect-current');
            var inspectMod = PT.modules.byId(id);
            var isInspect = inspectMod && String(inspectMod.Kind || '') === 'inspection';
            if (overview) {
                if (id === 'overview' || (page === 'index.html' && id !== 'connectivity')) overview.classList.add('active');
                else overview.classList.remove('active');
            }
            if (inspect && isInspect)
                inspect.classList.add('active');
            if (current && isInspect) {
                current.textContent = PT.modules.label(inspectMod);
            } else if (current) {
                current.textContent = '';
            }
        },
        mountInspectionMenu: function () {
            var self = this;
            var toggle = document.getElementById('inspect-toggle');
            var menu = document.getElementById('inspect-menu');
            if (!toggle || !menu || !PT.modules) return;
            this.renderInspectionMenu();
            toggle.addEventListener('click', function (ev) {
                ev.preventDefault();
                ev.stopPropagation();
                self.toggleMenu(!menu.hidden ? false : true);
            });
            toggle.addEventListener('keydown', function (ev) {
                if (ev.key === 'ArrowDown' || ev.key === 'Enter' || ev.key === ' ') {
                    ev.preventDefault();
                    self.toggleMenu(true);
                    self.focusMenuItem(0);
                }
            });
        },
        renderInspectionMenu: function (needle) {
            var menu = document.getElementById('inspect-menu');
            if (!menu || !PT.modules) return;
            var inspections = PT.modules.inspections();
            var q = String(needle || '').trim().toLowerCase();
            if (q) {
                inspections = inspections.filter(function (mod) {
                    var blob = (PT.modules.label(mod) + ' ' + PT.modules.description(mod) + ' ' + (mod.Id || '')).toLowerCase();
                    return blob.indexOf(q) >= 0;
                });
            }
            var favs = readList(FAV_KEY);
            var recents = readList(RECENT_KEY);
            var current = PT.modules.currentId();
            var many = PT.modules.inspections().length >= 6;
            var html = '';
            html += '<div class="inspect-menu-head">';
            html += '<input id="inspect-search" type="search" autocomplete="off" placeholder="' + t('inspect_search', '검수 검색') + '">';
            html += '</div>';
            html += this.menuSection(t('inspect_fav', '즐겨찾기'), this.pickMods(favs, inspections), current, 'fav');
            html += this.menuSection(t('inspect_recent', '최근 사용'), this.pickMods(recents, inspections), current, 'recent');
            if (!inspections.length) {
                html += '<div class="inspect-empty">' + t('inspect_empty', '표시할 검수 항목이 없습니다.') + '</div>';
            } else if (many) {
                html += '<div class="inspect-groups cols-' + (inspections.length >= 12 ? '3' : '2') + '">';
                var groups = {};
                var order = [];
                inspections.forEach(function (mod) {
                    var g = PT.modules.group(mod) || t('nav_inspect', '정합성 검수');
                    if (!groups[g]) { groups[g] = []; order.push(g); }
                    groups[g].push(mod);
                });
                order.forEach(function (g) {
                    html += '<section class="inspect-group"><h3>' + g + '</h3>';
                    groups[g].forEach(function (mod) { html += PT.shell.menuItem(mod, current, favs); });
                    html += '</section>';
                });
                html += '</div>';
            } else {
                html += '<div class="inspect-list">';
                inspections.forEach(function (mod) { html += PT.shell.menuItem(mod, current, favs); });
                html += '</div>';
            }
            menu.innerHTML = html;
            menu.classList.toggle('is-mega', many);
            var search = document.getElementById('inspect-search');
            if (search) {
                search.value = needle || '';
                search.addEventListener('input', function () {
                    PT.shell.renderInspectionMenu(search.value);
                    var again = document.getElementById('inspect-search');
                    if (again) { again.focus(); again.setSelectionRange(again.value.length, again.value.length); }
                });
                search.addEventListener('keydown', function (ev) {
                    if (ev.key === 'ArrowDown') { ev.preventDefault(); PT.shell.focusMenuItem(0); }
                    if (ev.key === 'Escape') { ev.preventDefault(); PT.shell.toggleMenu(false); }
                });
            }
            menu.querySelectorAll('[data-fav]').forEach(function (btn) {
                btn.addEventListener('click', function (ev) {
                    ev.preventDefault();
                    ev.stopPropagation();
                    PT.shell.toggleFavorite(btn.getAttribute('data-fav'));
                    PT.shell.renderInspectionMenu(q);
                });
            });
            menu.querySelectorAll('.inspect-item').forEach(function (item, idx) {
                item.addEventListener('keydown', function (ev) {
                    if (ev.key === 'ArrowDown') { ev.preventDefault(); PT.shell.focusMenuItem(idx + 1); }
                    if (ev.key === 'ArrowUp') { ev.preventDefault(); PT.shell.focusMenuItem(idx - 1); }
                    if (ev.key === 'Escape') { ev.preventDefault(); PT.shell.toggleMenu(false); }
                });
            });
        },
        menuSection: function (title, mods, current, kind) {
            if (!mods.length) return '';
            var favs = readList(FAV_KEY);
            var html = '<div class="inspect-section" data-kind="' + kind + '"><div class="inspect-section-title">' + title + '</div>';
            mods.forEach(function (mod) { html += PT.shell.menuItem(mod, current, favs); });
            html += '</div>';
            return html;
        },
        menuItem: function (mod, current, favs) {
            var favKey = PT.modules.canonicalId ? PT.modules.canonicalId(mod.Id) : mod.Id;
            var on = favs.some(function (id) {
                var key = PT.modules.canonicalId ? PT.modules.canonicalId(id) : id;
                return key === favKey;
            });
            var active = mod.Id === current ? ' is-current' : '';
            var icon = mod.Icon ? ('bi ' + mod.Icon) : 'bi bi-grid';
            return '<div class="inspect-row' + active + '">' +
                '<a class="inspect-item" href="' + this.moduleHref(mod) + '" tabindex="0">' +
                '<i class="' + icon + '" aria-hidden="true"></i>' +
                '<span class="inspect-copy"><strong>' + PT.modules.label(mod) + '</strong>' +
                '<small>' + PT.modules.description(mod) + '</small></span></a>' +
                '<button type="button" class="inspect-fav' + (on ? ' is-on' : '') + '" data-fav="' + mod.Id + '" aria-pressed="' + (on ? 'true' : 'false') + '" title="' +
                t(on ? 'inspect_fav_remove' : 'inspect_fav_add', on ? '즐겨찾기 해제' : '즐겨찾기') + '">' +
                '<i class="bi ' + (on ? 'bi-star-fill' : 'bi-star') + '" aria-hidden="true"></i></button></div>';
        },
        pickMods: function (ids, pool) {
            var map = {};
            pool.forEach(function (mod) { map[mod.Id] = mod; });
            var out = [];
            (ids || []).forEach(function (id) {
                var key = PT.modules.canonicalId ? PT.modules.canonicalId(id) : id;
                var found = null;
                pool.forEach(function (mod) {
                    var modKey = PT.modules.canonicalId ? PT.modules.canonicalId(mod.Id) : mod.Id;
                    if (modKey === key) found = mod;
                });
                if (found) out.push(found);
            });
            return out;
        },
        toggleFavorite: function (id) {
            var key = PT.modules && PT.modules.canonicalId ? PT.modules.canonicalId(id) : id;
            var current = readList(FAV_KEY).map(function (item) {
                return PT.modules && PT.modules.canonicalId ? PT.modules.canonicalId(item) : item;
            });
            var list = current.filter(function (item) { return item !== key; });
            if (current.indexOf(key) < 0) list.unshift(key);
            writeList(FAV_KEY, list.slice(0, 20));
        },
        recordRecent: function () {
            var id = PT.modules.currentId();
            var mod = PT.modules.byId(id);
            if (!mod || String(mod.Kind || '') !== 'inspection' || mod.Implemented === false) return;
            var list = readList(RECENT_KEY).filter(function (item) { return item !== id; });
            list.unshift(id);
            writeList(RECENT_KEY, list.slice(0, 8));
        },
        toggleMenu: function (open) {
            var menu = document.getElementById('inspect-menu');
            var toggle = document.getElementById('inspect-toggle');
            if (!menu || !toggle) return;
            menu.hidden = !open;
            toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
            if (open) {
                this.closeSettings();
                this.renderInspectionMenu('');
                var search = document.getElementById('inspect-search');
                if (search) search.focus();
            }
        },
        focusMenuItem: function (index) {
            var items = document.querySelectorAll('#inspect-menu .inspect-item');
            if (!items.length) return;
            var i = index;
            if (i < 0) i = items.length - 1;
            if (i >= items.length) i = 0;
            items[i].focus();
        },
        mountSettings: function () {
            var self = this;
            var btn = document.getElementById('settings-open');
            var panel = document.getElementById('settings-panel');
            if (!btn || !panel) return;
            btn.addEventListener('click', function (ev) {
                ev.stopPropagation();
                var open = panel.hidden;
                panel.hidden = !open;
                btn.setAttribute('aria-expanded', open ? 'true' : 'false');
                if (open) self.toggleMenu(false);
            });
            var clearRecent = document.getElementById('settings-clear-recent');
            var clearFav = document.getElementById('settings-clear-fav');
            if (clearRecent) clearRecent.addEventListener('click', function () { writeList(RECENT_KEY, []); });
            if (clearFav) clearFav.addEventListener('click', function () { writeList(FAV_KEY, []); });
            if (PT.theme && typeof PT.theme.mount === 'function') PT.theme.mount();
        },
        closeSettings: function () {
            var panel = document.getElementById('settings-panel');
            var btn = document.getElementById('settings-open');
            if (panel) panel.hidden = true;
            if (btn) btn.setAttribute('aria-expanded', 'false');
        },
        mountResponsiveNav: function () {
            var toggle = document.getElementById('nav-toggle');
            var nav = document.getElementById('main-nav');
            if (!toggle || !nav) return;
            toggle.addEventListener('click', function (ev) {
                ev.stopPropagation();
                var open = !nav.classList.contains('is-open');
                nav.classList.toggle('is-open', open);
                toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
            });
        },
        bindGlobalClose: function () {
            var self = this;
            document.addEventListener('click', function (ev) {
                var menu = document.getElementById('inspect-menu');
                var inspect = document.getElementById('inspect-toggle');
                var panel = document.getElementById('settings-panel');
                var settings = document.getElementById('settings-open');
                var nav = document.getElementById('main-nav');
                var navBtn = document.getElementById('nav-toggle');
                if (menu && !menu.hidden && !menu.contains(ev.target) && ev.target !== inspect && !(inspect && inspect.contains(ev.target)))
                    self.toggleMenu(false);
                if (panel && !panel.hidden && !panel.contains(ev.target) && ev.target !== settings && !(settings && settings.contains(ev.target)))
                    self.closeSettings();
                if (nav && nav.classList.contains('is-open') && !nav.contains(ev.target) && ev.target !== navBtn && !(navBtn && navBtn.contains(ev.target))) {
                    nav.classList.remove('is-open');
                    if (navBtn) navBtn.setAttribute('aria-expanded', 'false');
                }
            });
            document.addEventListener('keydown', function (ev) {
                if (ev.key !== 'Escape') return;
                self.toggleMenu(false);
                self.closeSettings();
                var nav = document.getElementById('main-nav');
                var navBtn = document.getElementById('nav-toggle');
                if (nav) nav.classList.remove('is-open');
                if (navBtn) navBtn.setAttribute('aria-expanded', 'false');
            });
        },
        guardUnknownModule: function () {
            if (!PT.modules) return;
            var id = PT.modules.currentId();
            var known = id === 'overview' || id === 'connectivity' || id === 'connection' || id === 'rules' || id === 'progress';
            if (known) return;
            var mod = PT.modules.byId(id);
            var main = document.getElementById('main-container');
            if (!main) return;
            if (!mod || mod.Enabled === false || mod.Implemented === false) {
                if (PT.ui) PT.ui.empty(main);
                return;
            }
            if (mod.AdminOnly && document.documentElement.getAttribute('data-admin') !== '1') {
                main.innerHTML = '<div class="chart-container-wrapper"><h3 class="fw-bold">' +
                    t('admin_only_page', 'Admin only') + '</h3></div>';
            }
        },
        syncLineRail: function () {
            var rail = document.getElementById('line-rail');
            if (!rail || !PT.modules) return;
            var id = PT.modules.currentId();
            var mod = currentMod();
            var show = id !== 'overview' && (!mod || PT.modules.hasFeature(mod, 'line'));
            rail.hidden = !show;
            document.documentElement.classList.toggle('no-line-rail', !show);
        },
        paintToolbar: function () {
            var host = document.getElementById('page-toolbar');
            if (!host || !PT.modules) return;
            var mod = currentMod();
            var hasOwnPeriod = document.getElementById('comp-trend-buttons') || document.getElementById('trend-buttons');
            var hasOwnFilter = document.getElementById('result-filter-group');
            var showPeriod = mod && PT.modules.hasFeature(mod, 'period') && !hasOwnPeriod;
            var showFilter = mod && PT.modules.hasFeature(mod, 'filter') && !hasOwnFilter && document.getElementById('mainTable');
            if (!showPeriod && !showFilter) {
                host.hidden = true;
                host.innerHTML = '';
                return;
            }
            var html = '';
            if (showPeriod) {
                ['week', 'month', 'year'].forEach(function (mode) {
                    var on = PT.filters.period() === mode ? ' active' : '';
                    html += '<button type="button" class="btn btn-sm btn-outline-secondary' + on + '" data-shell-period="' + mode + '">' +
                        t(mode === 'week' ? 'chart_range_week' : (mode === 'month' ? 'chart_range_month' : 'chart_range_year'), mode) + '</button>';
                });
            }
            host.innerHTML = html;
            host.hidden = false;
            host.querySelectorAll('[data-shell-period]').forEach(function (btn) {
                btn.addEventListener('click', function () {
                    PT.filters.savePeriod(btn.getAttribute('data-shell-period'));
                    location.reload();
                });
            });
        },
        paintCrumb: function () {
            var host = document.getElementById('page-crumb');
            if (!host || !PT.modules) return;
            var id = PT.modules.currentId();
            var mod = PT.modules.byId(id);
            var page = pageName();
            var parts = [];
            parts.push('<a href="' + appendParams('index.html', {}) + '">' + t('nav_overview', 'Overview') + '</a>');
            if (id === 'overview') {
                host.innerHTML = parts.join('<span class="crumb-sep">/</span>');
                return;
            }
            if (id === 'rules' || id === 'progress') {
                parts.push('<span>' + (mod ? PT.modules.label(mod) : id) + '</span>');
            } else {
                parts.push('<a href="' + this.moduleHref(mod || PT.modules.inspections()[0]) + '">' + t('nav_inspect', '정합성 검수') + '</a>');
                parts.push('<span>' + (mod ? PT.modules.label(mod) : t('nav_summary', '연결율')) + '</span>');
                var line = PT.modules.currentLine();
                if (line && (page.indexOf('connectivity_') === 0 || (page.indexOf('report_') === 0 && page.indexOf('report_progress_') !== 0)))
                    parts.push('<span>' + (PT.getLineName ? PT.getLineName(line) : line) + '</span>');
            }
            host.innerHTML = parts.join('<span class="crumb-sep">/</span>');
        },
        paintFooter: function () {
            var src = document.getElementById('meta-date');
            var dest = document.getElementById('page-footer-date');
            if (!dest) return;
            dest.textContent = src && src.textContent ? src.textContent : '';
        },
        applySavedFilters: function () {
            if (!PT.filters) return;
            var period = PT.filters.period();
            var periodBtn = document.querySelector('#comp-trend-buttons .btn[data-mode="' + period + '"], #trend-buttons .btn[data-mode="' + period + '"]');
            if (periodBtn && !periodBtn.classList.contains('active'))
                periodBtn.click();
            var result = PT.filters.result();
            if (result) {
                var chip = document.querySelector('#result-filter-group button[data-filter="' + result + '"]');
                if (chip && !chip.classList.contains('active'))
                    chip.click();
            }
        },
        decorateLinks: function () {
            var self = this;
            document.querySelectorAll('a[href]').forEach(function (a) {
                var href = a.getAttribute('href');
                if (!href || href.charAt(0) === '#') return;
                var extra = {};
                var path = href.split('?')[0];
                if (targetSupports(path, 'period') && PT.filters.period() && PT.filters.period() !== 'week')
                    extra.period = PT.filters.period();
                var file = path.split('/').pop();
                if (targetSupports(path, 'filter') && /^(report_(?!progress_)|connectivity_)/.test(file) && PT.filters.result())
                    extra.filter = PT.filters.result();
                var next = appendParams(href, extra);
                if (next && next !== href) a.setAttribute('href', next);
            });
        }
    };
})(window.PocTrace);
