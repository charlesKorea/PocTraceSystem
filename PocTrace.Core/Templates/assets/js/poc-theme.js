'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    var SKIN_KEY = 'poc_theme_id';
    var MODE_KEY = 'poc_theme_mode';
    var LEGACY_KEY = 'poc_theme';
    var DEFAULT_SKIN = 'poc-classic';
    var MODES = { light: 1, dark: 1, system: 1 };

    var REGISTRY = [
        {
            id: 'poc-classic',
            name: { ko: 'Poc Classic', en: 'Poc Classic', zh: 'Poc Classic' },
            desc: {
                ko: '현재 Daily Report 색과 화면의 원형.',
                en: 'Original Daily Report colors and layout.',
                zh: '当前 Daily Report 的原始配色与布局。'
            },
            modes: ['light', 'dark'],
            swatch: { a: '#5b8def', b: '#fff6ec' },
            colors: { primary: '#5b8def', background: '#fff6ec' },
            swatches: { light: ['#5b8def', '#fff6ec', '#7a6ff0', '#ffffff'], dark: ['#5eead4', '#0c0e12', '#9ecbff', '#1c1c1e'] }
        },
        {
            id: 'arctic-blue',
            name: { ko: 'Arctic Blue', en: 'Arctic Blue', zh: 'Arctic Blue' },
            desc: {
                ko: '밝은 업무용 화면. 기본색 #2563EB.',
                en: 'Bright business layout. Primary #2563EB.',
                zh: '明亮的业务界面。主色 #2563EB。'
            },
            modes: ['light', 'dark'],
            swatch: { a: '#2563EB', b: '#F4F7FB' },
            colors: { primary: '#2563EB', background: '#F4F7FB' },
            swatches: { light: ['#2563EB', '#F4F7FB', '#0EA5E9', '#ffffff'], dark: ['#60A5FA', '#0B1220', '#38BDF8', '#111827'] }
        },
        {
            id: 'graphite',
            name: { ko: 'Graphite', en: 'Graphite', zh: 'Graphite' },
            desc: {
                ko: '절제된 무채색 Enterprise 화면. 기본색 #334155.',
                en: 'Restrained achromatic enterprise dashboard. Primary #334155.',
                zh: '克制的无彩色企业看板。主色 #334155。'
            },
            modes: ['light', 'dark'],
            swatch: { a: '#334155', b: '#F1F5F9' },
            colors: { primary: '#334155', background: '#F1F5F9' },
            swatches: { light: ['#334155', '#F1F5F9', '#64748B', '#ffffff'], dark: ['#CBD5E1', '#0F172A', '#94A3B8', '#1E293B'] }
        },
        {
            id: 'ocean-teal',
            name: { ko: 'Ocean Teal', en: 'Ocean Teal', zh: 'Ocean Teal' },
            desc: {
                ko: '청록 엔지니어링 화면. 기본색 #0D9488.',
                en: 'Teal engineering layout. Primary #0D9488.',
                zh: '青绿工程界面。主色 #0D9488。'
            },
            modes: ['light', 'dark'],
            swatch: { a: '#0D9488', b: '#F0FDFA' },
            colors: { primary: '#0D9488', background: '#F0FDFA' },
            swatches: { light: ['#0D9488', '#F0FDFA', '#0891B2', '#ffffff'], dark: ['#2DD4BF', '#042F2E', '#22D3EE', '#134E4A'] }
        },
        {
            id: 'midnight',
            name: { ko: 'Midnight', en: 'Midnight', zh: 'Midnight' },
            desc: {
                ko: '차분한 저조도 화면. 기본색 #818CF8.',
                en: 'Calm low-light layout. Primary #818CF8.',
                zh: '沉静的低照度界面。主色 #818CF8。'
            },
            modes: ['light', 'dark'],
            swatch: { a: '#818CF8', b: '#0B0B12' },
            colors: { primary: '#818CF8', background: '#0B0B12' },
            swatches: { light: ['#4F46E5', '#F5F3FF', '#818CF8', '#ffffff'], dark: ['#818CF8', '#0B0B12', '#C7D2FE', '#16161F'] }
        }
    ];

    var SKINS = {};
    REGISTRY.forEach(function (item) { SKINS[item.id] = item; });

    function t(key, fallback) {
        if (typeof window.T === 'function') {
            var text = window.T(key);
            if (text && text !== key) return text;
        }
        return fallback || key;
    }

    function lang() {
        if (window.PocTracePrefs && typeof PocTracePrefs.getLang === 'function')
            return PocTracePrefs.getLang();
        return document.documentElement.getAttribute('data-lang') || 'ko';
    }

    function readStore(key) {
        try { return localStorage.getItem(key) || ''; } catch (e) { return ''; }
    }

    function writeStore(key, value) {
        try { localStorage.setItem(key, value); return true; } catch (e) { return false; }
    }

    function systemDark() {
        try { return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches; }
        catch (e) { return false; }
    }

    function resolveMode(mode) {
        if (mode === 'system') return systemDark() ? 'dark' : 'light';
        return mode === 'dark' ? 'dark' : 'light';
    }

    function currentSkin() {
        var id = document.documentElement.getAttribute('data-theme-id') || readStore(SKIN_KEY) || DEFAULT_SKIN;
        return SKINS[id] ? id : DEFAULT_SKIN;
    }

    function currentMode() {
        var mode = document.documentElement.getAttribute('data-theme-mode') || readStore(MODE_KEY);
        if (MODES[mode]) return mode;
        return readStore(LEGACY_KEY) === 'dark' ? 'dark' : 'light';
    }

    function applyDom(skin, mode) {
        var resolved = resolveMode(mode);
        var root = document.documentElement;
        root.setAttribute('data-theme-id', skin);
        root.setAttribute('data-theme-mode', mode);
        root.setAttribute('data-theme', resolved);
        root.setAttribute('data-bs-theme', resolved);
        root.style.colorScheme = resolved;
        if (window.PocTracePrefs) {
            PocTracePrefs.setTheme(resolved);
            if (typeof PocTracePrefs.setSkin === 'function') PocTracePrefs.setSkin(skin);
            if (typeof PocTracePrefs.setMode === 'function') PocTracePrefs.setMode(mode);
        }
        var toggle = document.getElementById('theme-toggle');
        if (toggle) toggle.setAttribute('aria-pressed', resolved === 'dark' ? 'true' : 'false');
    }

    function persist(skin, mode) {
        var resolved = resolveMode(mode);
        writeStore(SKIN_KEY, skin);
        writeStore(MODE_KEY, mode);
        writeStore(LEGACY_KEY, resolved);
    }

    function paintPicker() {
        var host = document.getElementById('theme-engine');
        if (!host) return;
        var skin = currentSkin();
        var mode = currentMode();
        var code = lang();
        var html = '<div class="theme-engine-label">' + t('theme_pick', '테마') + '</div><div class="theme-list">';
        REGISTRY.forEach(function (item) {
            var on = item.id === skin ? ' is-on' : '';
            html += '<button type="button" class="theme-card' + on + '" data-theme-id="' + item.id + '">' +
                '<span class="theme-swatch" style="--swatch-a:' + item.swatch.a + ';--swatch-b:' + item.swatch.b + '"></span>' +
                '<span><strong>' + (item.name[code] || item.name.en) + '</strong><small>' +
                (item.desc[code] || item.desc.en) + '</small></span></button>';
        });
        html += '</div><div class="theme-engine-label">' + t('theme_mode', '모드') + '</div><div class="theme-modes">';
        [['light', t('theme_light', '라이트')], ['dark', t('theme_dark', '다크')], ['system', t('theme_system', '시스템')]].forEach(function (pair) {
            html += '<button type="button" data-theme-mode="' + pair[0] + '"' + (mode === pair[0] ? ' class="is-on"' : '') + '>' + pair[1] + '</button>';
        });
        html += '</div>';
        host.innerHTML = html;
        host.querySelectorAll('[data-theme-id]').forEach(function (btn) {
            btn.addEventListener('click', function (ev) {
                ev.stopPropagation();
                PT.theme.setSkin(btn.getAttribute('data-theme-id'));
            });
        });
        host.querySelectorAll('[data-theme-mode]').forEach(function (btn) {
            btn.addEventListener('click', function (ev) {
                ev.stopPropagation();
                PT.theme.setMode(btn.getAttribute('data-theme-mode'));
            });
        });
    }

    function afterApply() {
        paintPicker();
        if (typeof PT.refreshChartTheme === 'function') PT.refreshChartTheme();
        try {
            window.dispatchEvent(new CustomEvent('poc-theme-change', {
                detail: { skin: currentSkin(), mode: currentMode(), theme: resolveMode(currentMode()) }
            }));
        } catch (e) {}
    }

    PT.theme = {
        registry: function () { return REGISTRY.slice(); },
        getSkin: currentSkin,
        getMode: currentMode,
        getResolved: function () { return resolveMode(currentMode()); },
        preview: function (id, mode) {
            var skin = SKINS[id] ? id : currentSkin();
            var next = MODES[mode] ? mode : currentMode();
            applyDom(skin, next);
            afterApply();
        },
        setSkin: function (id) {
            var skin = SKINS[id] ? id : DEFAULT_SKIN;
            var mode = currentMode();
            applyDom(skin, mode);
            persist(skin, mode);
            afterApply();
        },
        setMode: function (mode) {
            var next = MODES[mode] ? mode : 'light';
            var skin = currentSkin();
            applyDom(skin, next);
            persist(skin, next);
            afterApply();
        },
        persistCurrent: function () {
            persist(currentSkin(), currentMode());
        },
        toggleResolved: function () {
            var resolved = resolveMode(currentMode());
            this.setMode(resolved === 'dark' ? 'light' : 'dark');
        },
        mount: function () {
            applyDom(currentSkin(), currentMode());
            paintPicker();
        },
        token: function (name, fallback) {
            var value = '';
            try { value = getComputedStyle(document.documentElement).getPropertyValue(name); } catch (e) { value = ''; }
            value = (value || '').trim();
            return value || fallback || '';
        }
    };

    if (window.matchMedia) {
        try {
            var mq = window.matchMedia('(prefers-color-scheme: dark)');
            var onChange = function () {
                if (currentMode() === 'system') {
                    applyDom(currentSkin(), 'system');
                    if (!(PT.settings && PT.settings.isOpen && PT.settings.isOpen()))
                        persist(currentSkin(), 'system');
                    afterApply();
                }
            };
            if (mq.addEventListener) mq.addEventListener('change', onChange);
            else if (mq.addListener) mq.addListener(onChange);
        } catch (e) {}
    }
})(window.PocTrace);
