'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    var DENSITY = { comfortable: 1, 'default': 1, compact: 1 };
    var FONTS = { sm: 1, md: 1, lg: 1 };
    var LANGS = { ko: 1, en: 1, zh: 1 };
    var STARTS = { overview: 1, connectivity: 1, rules: 1, progress: 1 };
    var KEYS = {
        density: 'poc_density',
        font: 'poc_font',
        start: 'poc_start',
        motion: 'poc_motion',
        lang: 'poc_lang',
        fav: 'poc_fav_modules'
    };
    var DEFAULTS = {
        skin: 'poc-classic',
        mode: 'light',
        density: 'default',
        font: 'md',
        lang: 'ko',
        start: 'overview',
        motion: 'full',
        fav: []
    };
    var GRID_TITLES = {
        Tag: 'header_eqp',
        ConstCode: 'header_cc',
        Process: 'header_proc',
        Result: 'header_res',
        EqpQty: 'th_eq_qty',
        TotalPoc: 'header_poc',
        IssueCount: 'header_issue',
        PocRate: 'header_poc_rate',
        Actions: 'header_detail'
    };

    var open = false;
    var section = 'design';
    var snapshot = null;
    var draft = null;
    var lastFocus = null;
    var previewSkin = '';

    function t(key, fallback) {
        if (typeof window.T === 'function') {
            var text = window.T(key);
            if (text && text !== key) return text;
        }
        return fallback || key;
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
            return Array.isArray(list) ? list.slice() : [];
        } catch (e) { return []; }
    }

    function writeList(key, list) {
        try { localStorage.setItem(key, JSON.stringify(list || [])); return true; } catch (e) { return false; }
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

    function pageName() {
        var path = (location.pathname || location.href || '').split('?')[0].split('#')[0];
        var parts = path.split(/[/\\]/);
        return (parts[parts.length - 1] || 'index.html').toLowerCase();
    }

    function currentSkin() {
        return PT.theme && PT.theme.getSkin ? PT.theme.getSkin() : (document.documentElement.getAttribute('data-theme-id') || DEFAULTS.skin);
    }

    function currentMode() {
        return PT.theme && PT.theme.getMode ? PT.theme.getMode() : (document.documentElement.getAttribute('data-theme-mode') || DEFAULTS.mode);
    }

    function resolvedTheme() {
        return PT.theme && PT.theme.getResolved ? PT.theme.getResolved() : (document.documentElement.getAttribute('data-theme') || 'light');
    }

    function pick(queryVal, storeVal, allowed, fallback) {
        if (queryVal && allowed[queryVal]) return queryVal;
        if (storeVal && allowed[storeVal]) return storeVal;
        return fallback;
    }

    function readSaved() {
        var query = queryMap();
        var start = pick(query.start, readStore(KEYS.start), STARTS, DEFAULTS.start);
        if (PT.modules && start !== 'overview' && !STARTS[start]) {
            var mod = PT.modules.byId(start);
            if (!mod || String(mod.Kind || '') !== 'inspection') start = DEFAULTS.start;
        }
        return {
            skin: currentSkin(),
            mode: currentMode(),
            density: pick(query.den, readStore(KEYS.density), DENSITY, DEFAULTS.density),
            font: pick(query.font, readStore(KEYS.font), FONTS, DEFAULTS.font),
            lang: (window.PocTracePrefs && PocTracePrefs.getLang) ? PocTracePrefs.getLang() : pick(query.lang, readStore(KEYS.lang), LANGS, DEFAULTS.lang),
            start: start,
            motion: pick(query.motion, readStore(KEYS.motion), { reduce: 1, full: 1 }, DEFAULTS.motion),
            fav: readList(KEYS.fav)
        };
    }

    function applyDisplay(state) {
        var root = document.documentElement;
        root.setAttribute('data-density', state.density);
        root.setAttribute('data-font', state.font);
        root.setAttribute('data-motion', state.motion);
        if (window.PocTracePrefs && typeof PocTracePrefs.setDisplay === 'function')
            PocTracePrefs.setDisplay(state.density, state.font, state.motion, state.start);
    }

    function applyTheme(state, persist) {
        if (!PT.theme) return;
        if (persist) {
            if (PT.theme.getSkin() !== state.skin) PT.theme.setSkin(state.skin);
            if (PT.theme.getMode() !== state.mode) PT.theme.setMode(state.mode);
            return;
        }
        if (typeof PT.theme.preview === 'function') PT.theme.preview(state.skin, state.mode);
    }

    function applyLang(code, persist) {
        if (!LANGS[code]) code = DEFAULTS.lang;
        if (window.PocTracePrefs && typeof PocTracePrefs.setLang === 'function') PocTracePrefs.setLang(code);
        document.documentElement.lang = code === 'zh' ? 'zh-CN' : (code === 'en' ? 'en' : 'ko');
        document.documentElement.setAttribute('data-lang', code);
        var sel = document.getElementById('lang-selector');
        if (sel) sel.value = code;
        if (typeof window.applyLanguage === 'function') window.applyLanguage();
        relabelChrome();
        if (persist) writeStore(KEYS.lang, code);
    }

    function relabelChrome() {
        if (PT.shell && typeof PT.shell.paintCrumb === 'function') PT.shell.paintCrumb();
        if (PT.shell && typeof PT.shell.renderInspectionMenu === 'function') PT.shell.renderInspectionMenu();
        if (PT.shell && typeof PT.shell.paintFooter === 'function') PT.shell.paintFooter();
        var api = PT.state && PT.state.dataTableInstance;
        if (api && api.columns) {
            try {
                api.columns().every(function () {
                    var colName = this.settings().aoColumns[this.index()].name;
                    var key = GRID_TITLES[colName];
                    if (!key) return;
                    var header = this.header();
                    if (header) header.textContent = t(key, header.textContent);
                });
            } catch (e) {}
            var title = document.querySelector('div.dt-custom-title h5');
            if (title) title.innerHTML = '<i class="bi bi-table" aria-hidden="true"></i> ' + t('header_detail', '상세');
            var excel = document.querySelector('div.btn-excel-wrapper a');
            if (excel) {
                var icon = excel.querySelector('i');
                excel.textContent = '';
                if (icon) excel.appendChild(icon);
                excel.appendChild(document.createTextNode(' ' + t('btn_export', 'Export')));
            }
        }
        if (typeof IS_OVERVIEW !== 'undefined' && IS_OVERVIEW === true && typeof PT.renderOverview === 'function')
            PT.renderOverview();
        else if (typeof IS_SUMMARY !== 'undefined' && IS_SUMMARY === true && PT.connectivity && typeof PT.connectivity.renderSummary === 'function')
            PT.connectivity.renderSummary(typeof SUMMARY_DATA !== 'undefined' ? SUMMARY_DATA : [], typeof HISTORY_DATA_MAP !== 'undefined' ? HISTORY_DATA_MAP : {});
        else if (typeof IS_RULES_PAGE !== 'undefined' && IS_RULES_PAGE === true && typeof PT.renderRulesPage === 'function')
            PT.renderRulesPage(typeof RULES_CATALOG !== 'undefined' ? RULES_CATALOG : [], typeof RULES_HISTORY !== 'undefined' ? RULES_HISTORY : [], typeof RULES_META !== 'undefined' ? RULES_META : {});
        else if (typeof IS_PROGRESS_PAGE !== 'undefined' && IS_PROGRESS_PAGE === true && typeof PT.renderProgressPage === 'function')
            PT.renderProgressPage(typeof PROGRESS_DATA !== 'undefined' ? PROGRESS_DATA : [], typeof PROGRESS_HISTORY !== 'undefined' ? PROGRESS_HISTORY : [], typeof PROGRESS_META !== 'undefined' ? PROGRESS_META : {});
        if (PT.shell && typeof PT.shell.afterRender === 'function' && !(PT.state && PT.state.dataTableInstance))
            PT.shell.afterRender();
        else if (PT.shell && typeof PT.shell.decorateLinks === 'function')
            PT.shell.decorateLinks();
    }

    function applyDraft(liveLang) {
        if (!draft) return;
        applyTheme(draft, false);
        applyDisplay(draft);
        if (liveLang) applyLang(draft.lang, false);
        paint();
    }

    function persistDraft() {
        if (!draft) return;
        applyTheme(draft, true);
        applyDisplay(draft);
        applyLang(draft.lang, true);
        writeStore(KEYS.density, draft.density);
        writeStore(KEYS.font, draft.font);
        writeStore(KEYS.start, draft.start);
        writeStore(KEYS.motion, draft.motion);
        writeList(KEYS.fav, draft.fav);
        if (window.PocTracePrefs && typeof PocTracePrefs.commitSoft === 'function')
            PocTracePrefs.commitSoft();
        if (PT.shell && typeof PT.shell.renderInspectionMenu === 'function') PT.shell.renderInspectionMenu();
        if (window.PocTracePrefs && !PocTracePrefs.storageOk) {
            var path = location.pathname || String(location.href || '').split('#')[0].split('?')[0];
            location.href = PocTracePrefs.href(path + (location.hash || ''));
        }
    }

    function restoreSnapshot() {
        if (!snapshot) return;
        draft = cloneState(snapshot);
        applyTheme(draft, false);
        applyDisplay(draft);
        applyLang(draft.lang, false);
    }

    function cloneState(src) {
        return {
            skin: src.skin,
            mode: src.mode,
            density: src.density,
            font: src.font,
            lang: src.lang,
            start: src.start,
            motion: src.motion,
            fav: (src.fav || []).slice()
        };
    }

    function miniHtml(skin, theme) {
        return '<div class="theme-mini" data-preview-id="' + skin + '" data-preview-theme="' + theme + '" aria-hidden="true">' +
            '<div class="tm-top"><span class="tm-brand"></span><span>Overview</span><span class="tm-nav">Inspect</span><span class="tm-gear"></span></div>' +
            '<div class="tm-body">' +
            '<div class="tm-kpis"><div><b>98.4%</b><small>Rate</small></div><div><b>120</b><small>EQ</small></div><div><b>3</b><small>Issue</small></div></div>' +
            '<div class="tm-bars"><i style="height:62%"></i><i style="height:84%"></i><i style="height:48%"></i><i style="height:73%"></i><i style="height:56%"></i></div>' +
            '<div class="tm-table"><span>EQ-01</span><span class="tm-pass">PASS</span><span>EQ-02</span><span class="tm-fail">FAIL</span></div>' +
            '</div></div>';
    }

    function swatches(item, theme) {
        var light = theme !== 'dark';
        var colors = item.swatches && item.swatches[light ? 'light' : 'dark']
            ? item.swatches[light ? 'light' : 'dark']
            : [item.colors.primary, item.colors.background, item.swatch.a];
        return colors.map(function (color) {
            return '<span class="theme-chip" style="background:' + color + '"></span>';
        }).join('');
    }

    function sectionButton(id, label) {
        return '<button type="button" class="settings-tab' + (section === id ? ' is-on' : '') + '" data-settings-tab="' + id + '" role="tab" aria-selected="' + (section === id ? 'true' : 'false') + '">' + label + '</button>';
    }

    function choice(name, value, current, label) {
        var on = current === value;
        return '<button type="button" class="settings-choice' + (on ? ' is-on' : '') + '" data-choice="' + name + '" data-value="' + value + '" aria-pressed="' + (on ? 'true' : 'false') + '">' + label + '</button>';
    }

    function startOptions() {
        var html = '<option value="overview"' + (draft.start === 'overview' ? ' selected' : '') + '>' + t('nav_overview', 'Overview') + '</option>';
        html += '<option value="connectivity"' + (draft.start === 'connectivity' ? ' selected' : '') + '>' + t('nav_inspect', '정합성 검수') + '</option>';
        var admin = document.documentElement.getAttribute('data-admin') === '1';
        if (admin) {
            html += '<option value="rules"' + (draft.start === 'rules' ? ' selected' : '') + '>Check Rules</option>';
            html += '<option value="progress"' + (draft.start === 'progress' ? ' selected' : '') + '>Design Progress</option>';
        }
        if (PT.modules) {
            PT.modules.inspections().forEach(function (mod) {
                var id = PT.modules.canonicalId ? PT.modules.canonicalId(mod.Id) : mod.Id;
                html += '<option value="' + id + '"' + (draft.start === id ? ' selected' : '') + '>' + PT.modules.label(mod) + '</option>';
            });
        }
        return html;
    }

    function favHtml() {
        if (!PT.modules) return '<p class="settings-hint">' + t('inspect_empty', '표시할 검수 항목이 없습니다.') + '</p>';
        var html = '<div class="settings-favs">';
        PT.modules.inspections().forEach(function (mod) {
            var id = PT.modules.canonicalId ? PT.modules.canonicalId(mod.Id) : mod.Id;
            var on = draft.fav.indexOf(id) >= 0 || draft.fav.indexOf(mod.Id) >= 0;
            html += '<label class="settings-check"><input type="checkbox" data-fav="' + id + '"' + (on ? ' checked' : '') + '> ' + PT.modules.label(mod) + '</label>';
        });
        html += '</div>';
        return html;
    }

    function themeCards() {
        var list = PT.theme && PT.theme.registry ? PT.theme.registry() : [];
        var theme = resolvedTheme();
        var code = draft.lang;
        var html = '<div class="settings-theme-grid" role="listbox" aria-label="' + t('theme_pick', '테마') + '">';
        list.forEach(function (item) {
            var on = item.id === draft.skin;
            html += '<div class="theme-pick' + (on ? ' is-on' : '') + '" role="option" aria-selected="' + (on ? 'true' : 'false') + '" tabindex="0" data-theme-card="' + item.id + '">' +
                '<div class="theme-pick-preview">' + miniHtml(item.id, theme) +
                '<img class="theme-pick-shot" alt="" data-theme-shot="' + item.id + '" src="./assets/img/themes/' + item.id + '-' + theme + '.png" hidden>' +
                '</div>' +
                '<div class="theme-pick-meta"><strong>' + (item.name[code] || item.name.en) + '</strong>' +
                '<small>' + (item.desc[code] || item.desc.en) + '</small>' +
                '<span class="theme-chips">' + swatches(item, theme) + '</span></div>' +
                '<span class="theme-check" aria-hidden="true">' + (on ? '✓' : '') + '</span>' +
                '<button type="button" class="theme-preview-btn" data-theme-preview="' + item.id + '">' + t('settings_preview', '미리보기') + '</button>' +
                '</div>';
        });
        html += '</div>';
        return html;
    }

    function paint() {
        var body = document.getElementById('settings-body');
        var tabs = document.getElementById('settings-tabs');
        if (!body || !draft) return;
        if (tabs) {
            tabs.innerHTML =
                sectionButton('design', t('settings_sec_design', '화면 디자인')) +
                sectionButton('theme', t('settings_sec_theme', '테마')) +
                sectionButton('display', t('settings_sec_display', '표시 설정')) +
                sectionButton('lang', t('settings_sec_lang', '언어')) +
                sectionButton('reset', t('settings_sec_reset', '기본 설정 복원'));
        }
        var html = '';
        if (section === 'design') {
            html += '<p class="settings-lead">' + t('settings_design_lead', '밝기와 움직임을 고릅니다. 저장 전까지는 미리보기입니다.') + '</p>';
            html += '<div class="settings-label">' + t('theme_mode', '모드') + '</div><div class="settings-choices">';
            html += choice('mode', 'light', draft.mode, t('theme_light', '라이트'));
            html += choice('mode', 'dark', draft.mode, t('theme_dark', '다크'));
            html += choice('mode', 'system', draft.mode, t('theme_system', '시스템'));
            html += '</div>';
            html += '<label class="settings-check"><input type="checkbox" data-motion' + (draft.motion === 'reduce' ? ' checked' : '') + '> ' + t('settings_motion', '모션 최소화') + '</label>';
        } else if (section === 'theme') {
            html += '<p class="settings-lead">' + t('settings_theme_lead', '카드를 누르면 현재 화면에 바로 적용됩니다. 적용을 눌러야 저장됩니다.') + '</p>';
            html += themeCards();
        } else if (section === 'display') {
            html += '<p class="settings-lead">' + t('settings_display_lead', '밀도와 글자 크기는 표 데이터를 다시 읽지 않습니다.') + '</p>';
            html += '<div class="settings-label">' + t('settings_density', '화면 밀도') + '</div><div class="settings-choices">';
            html += choice('density', 'comfortable', draft.density, t('settings_density_comfy', '넓게'));
            html += choice('density', 'default', draft.density, t('settings_density_default', '기본'));
            html += choice('density', 'compact', draft.density, t('settings_density_compact', '촘촘히'));
            html += '</div>';
            html += '<div class="settings-label">' + t('settings_font', '글자 크기') + '</div><div class="settings-choices">';
            html += choice('font', 'sm', draft.font, t('settings_font_sm', '작게'));
            html += choice('font', 'md', draft.font, t('settings_font_md', '기본'));
            html += choice('font', 'lg', draft.font, t('settings_font_lg', '크게'));
            html += '</div>';
            html += '<label class="settings-label" for="settings-start">' + t('settings_start', '기본 시작 화면') + '</label>';
            html += '<select id="settings-start" class="form-select form-select-sm">' + startOptions() + '</select>';
            html += '<div class="settings-label">' + t('settings_fav', '즐겨찾기 검수 항목') + '</div>';
            html += favHtml();
        } else if (section === 'lang') {
            html += '<p class="settings-lead">' + t('settings_lang_lead', '화면 문구만 바꿉니다. 검수 데이터는 다시 불러오지 않습니다.') + '</p>';
            html += '<div class="settings-choices">';
            html += choice('lang', 'ko', draft.lang, '한국어');
            html += choice('lang', 'zh', draft.lang, '中文');
            html += choice('lang', 'en', draft.lang, 'English');
            html += '</div>';
        } else {
            html += '<p class="settings-lead">' + t('settings_reset_lead', '테마, 표시, 언어, 시작 화면을 기본값으로 되돌립니다. 적용 전에 취소하면 이전 설정으로 돌아갑니다.') + '</p>';
            html += '<button type="button" class="settings-action" data-settings-reset>' + t('settings_restore', '기본 설정 복원') + '</button>';
            html += '<button type="button" class="settings-action" id="settings-clear-recent">' + t('settings_clear_recent', '최근 사용 지우기') + '</button>';
            html += '<button type="button" class="settings-action" id="settings-clear-fav">' + t('settings_clear_fav', '즐겨찾기 지우기') + '</button>';
        }
        body.innerHTML = html;
        bindBody();
        showShots();
    }

    function showShots() {
        document.querySelectorAll('[data-theme-shot]').forEach(function (img) {
            img.addEventListener('load', function () {
                if (img.naturalWidth > 0) {
                    img.hidden = false;
                    var mini = img.parentNode && img.parentNode.querySelector('.theme-mini');
                    if (mini) mini.hidden = true;
                }
            });
            img.addEventListener('error', function () { img.hidden = true; });
            if (img.complete && img.naturalWidth > 0) {
                img.hidden = false;
                var mini = img.parentNode && img.parentNode.querySelector('.theme-mini');
                if (mini) mini.hidden = true;
            }
        });
    }

    function bindBody() {
        var body = document.getElementById('settings-body');
        if (!body) return;
        body.querySelectorAll('[data-choice]').forEach(function (btn) {
            btn.addEventListener('click', function (ev) {
                ev.stopPropagation();
                var name = btn.getAttribute('data-choice');
                var value = btn.getAttribute('data-value');
                draft[name] = value;
                applyDraft(name === 'lang');
            });
        });
        body.querySelectorAll('[data-theme-card]').forEach(function (card) {
            card.addEventListener('click', function (ev) {
                if (ev.target && ev.target.getAttribute('data-theme-preview')) return;
                ev.stopPropagation();
                draft.skin = card.getAttribute('data-theme-card');
                applyDraft(false);
            });
            card.addEventListener('keydown', function (ev) {
                if (ev.key === 'Enter' || ev.key === ' ') {
                    ev.preventDefault();
                    draft.skin = card.getAttribute('data-theme-card');
                    applyDraft(false);
                }
                if (ev.key === 'ArrowRight' || ev.key === 'ArrowDown' || ev.key === 'ArrowLeft' || ev.key === 'ArrowUp') {
                    ev.preventDefault();
                    moveCard(card, ev.key === 'ArrowLeft' || ev.key === 'ArrowUp' ? -1 : 1);
                }
            });
        });
        body.querySelectorAll('[data-theme-preview]').forEach(function (btn) {
            btn.addEventListener('click', function (ev) {
                ev.stopPropagation();
                previewSkin = btn.getAttribute('data-theme-preview');
                draft.skin = previewSkin;
                applyDraft(false);
                openPreview(previewSkin);
            });
        });
        var motion = body.querySelector('[data-motion]');
        if (motion) motion.addEventListener('change', function () {
            draft.motion = motion.checked ? 'reduce' : 'full';
            applyDraft(false);
        });
        var start = document.getElementById('settings-start');
        if (start) start.addEventListener('change', function () { draft.start = start.value; });
        body.querySelectorAll('[data-fav]').forEach(function (box) {
            box.addEventListener('change', function () {
                var id = box.getAttribute('data-fav');
                draft.fav = draft.fav.filter(function (item) { return item !== id; });
                if (box.checked) draft.fav.unshift(id);
            });
        });
        var reset = body.querySelector('[data-settings-reset]');
        if (reset) reset.addEventListener('click', function (ev) {
            ev.stopPropagation();
            draft = cloneState(DEFAULTS);
            applyDraft(true);
        });
        var clearRecent = document.getElementById('settings-clear-recent');
        var clearFav = document.getElementById('settings-clear-fav');
        if (clearRecent) clearRecent.addEventListener('click', function () { writeList('poc_recent_modules', []); });
        if (clearFav) clearFav.addEventListener('click', function () {
            draft.fav = [];
            writeList(KEYS.fav, []);
        });
    }

    function moveCard(card, step) {
        var cards = Array.prototype.slice.call(document.querySelectorAll('[data-theme-card]'));
        var index = cards.indexOf(card);
        var next = cards[index + step] || cards[step > 0 ? 0 : cards.length - 1];
        if (next) next.focus();
    }

    function openPreview(skin) {
        var layer = document.getElementById('theme-preview-layer');
        var host = document.getElementById('theme-preview-stage');
        if (!layer || !host) return;
        host.innerHTML = miniHtml(skin, resolvedTheme());
        layer.hidden = false;
        var close = document.getElementById('theme-preview-close');
        if (close) close.focus();
    }

    function closePreview() {
        var layer = document.getElementById('theme-preview-layer');
        if (layer) layer.hidden = true;
        previewSkin = '';
    }

    function focusables() {
        var sheet = document.querySelector('#settings-panel .settings-sheet');
        if (!sheet) return [];
        return Array.prototype.slice.call(sheet.querySelectorAll('button, [href], select, input, [tabindex="0"]'))
            .filter(function (el) { return !el.disabled && el.offsetParent !== null; });
    }

    function trap(ev) {
        if (!open || ev.key !== 'Tab') return;
        var list = focusables();
        if (!list.length) return;
        var first = list[0];
        var last = list[list.length - 1];
        if (ev.shiftKey && document.activeElement === first) {
            ev.preventDefault();
            last.focus();
        } else if (!ev.shiftKey && document.activeElement === last) {
            ev.preventDefault();
            first.focus();
        }
    }

    function setOpen(next) {
        var panel = document.getElementById('settings-panel');
        var btn = document.getElementById('settings-open');
        if (!panel) return;
        open = !!next;
        panel.hidden = !open;
        if (btn) btn.setAttribute('aria-expanded', open ? 'true' : 'false');
        document.documentElement.classList.toggle('settings-open', open);
    }

    function openCenter() {
        snapshot = readSaved();
        snapshot.skin = currentSkin();
        snapshot.mode = currentMode();
        draft = cloneState(snapshot);
        section = 'theme';
        lastFocus = document.activeElement;
        setOpen(true);
        paint();
        var close = document.getElementById('settings-close');
        if (close) close.focus();
        if (PT.shell && typeof PT.shell.toggleMenu === 'function') PT.shell.toggleMenu(false);
    }

    function closeCenter(save) {
        if (!open) return;
        closePreview();
        if (save) persistDraft();
        else restoreSnapshot();
        setOpen(false);
        snapshot = null;
        draft = null;
        var btn = document.getElementById('settings-open');
        if (lastFocus && typeof lastFocus.focus === 'function') lastFocus.focus();
        else if (btn) btn.focus();
    }

    function maybeStart() {
        var saved = readSaved();
        applyDisplay(saved);
        if (pageName() !== 'index.html') return;
        if (!saved.start || saved.start === 'overview') return;
        try {
            if (sessionStorage.getItem('poc_entered') === '1') return;
            sessionStorage.setItem('poc_entered', '1');
        } catch (e) { return; }
        var href = 'index.html';
        if (saved.start === 'connectivity') href = 'connectivity.html';
        else if (saved.start === 'rules') href = 'rules.html';
        else if (saved.start === 'progress') href = 'progress.html';
        else if (PT.modules) {
            var mod = PT.modules.byId(saved.start);
            if (mod) href = PT.modules.href(mod, PT.filters ? PT.filters.line() : '');
        }
        if (href === 'index.html') return;
        if (window.PocTracePrefs && typeof PocTracePrefs.href === 'function') href = PocTracePrefs.href(href);
        location.replace(href);
    }

    PT.settings = {
        isOpen: function () { return open; },
        open: openCenter,
        apply: function () { closeCenter(true); },
        cancel: function () { closeCenter(false); },
        mount: function () {
            var btn = document.getElementById('settings-open');
            var panel = document.getElementById('settings-panel');
            if (!btn || !panel) return;
            var saved = readSaved();
            applyDisplay(saved);
            btn.addEventListener('click', function (ev) {
                ev.stopPropagation();
                if (open) closeCenter(false);
                else openCenter();
            });
            panel.addEventListener('click', function (ev) { ev.stopPropagation(); });
            var backdrop = panel.querySelector('[data-settings-cancel]');
            if (backdrop && backdrop.classList.contains('settings-backdrop'))
                backdrop.addEventListener('click', function () { closeCenter(false); });
            var closeBtn = document.getElementById('settings-close');
            var cancelBtn = document.getElementById('settings-cancel');
            var applyBtn = document.getElementById('settings-apply');
            if (closeBtn) closeBtn.addEventListener('click', function () { closeCenter(false); });
            if (cancelBtn) cancelBtn.addEventListener('click', function () { closeCenter(false); });
            if (applyBtn) applyBtn.addEventListener('click', function () { closeCenter(true); });
            var tabs = document.getElementById('settings-tabs');
            if (tabs) tabs.addEventListener('click', function (ev) {
                var tab = ev.target.closest('[data-settings-tab]');
                if (!tab) return;
                section = tab.getAttribute('data-settings-tab');
                paint();
            });
            var previewClose = document.getElementById('theme-preview-close');
            var previewLayer = document.getElementById('theme-preview-layer');
            if (previewClose) previewClose.addEventListener('click', closePreview);
            if (previewLayer) previewLayer.addEventListener('click', function (ev) {
                if (ev.target === previewLayer) closePreview();
            });
            document.addEventListener('keydown', function (ev) {
                if (ev.key === 'Escape') {
                    if (previewSkin) { closePreview(); return; }
                    if (open) closeCenter(false);
                    return;
                }
                trap(ev);
            });
            maybeStart();
        },
        applyHeaderLang: function (code) {
            if (open && draft) {
                draft.lang = LANGS[code] ? code : draft.lang;
                applyDraft(true);
                return;
            }
            applyLang(code, true);
            if (window.PocTracePrefs && typeof PocTracePrefs.commitSoft === 'function') PocTracePrefs.commitSoft();
            if (window.PocTracePrefs && !PocTracePrefs.storageOk)
                location.href = PocTracePrefs.href((location.pathname || '') + (location.hash || ''));
        },
        applyHeaderTheme: function () {
            if (!PT.theme) return;
            var resolved = resolvedTheme();
            var next = resolved === 'dark' ? 'light' : 'dark';
            if (open && draft) {
                draft.mode = next;
                applyDraft(false);
                return;
            }
            PT.theme.setMode(next);
        }
    };
})(window.PocTrace);
