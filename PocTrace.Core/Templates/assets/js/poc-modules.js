'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    var FALLBACK = [{
        Id: 'connectivity',
        NameKo: '연결율',
        NameEn: 'Connection rate',
        NameZh: '连接率',
        DescriptionKo: 'POC 연결 합격률과 설비 검수 결과.',
        DescriptionEn: 'POC connection pass rate and equipment inspection.',
        DescriptionZh: 'POC 连接合格率与设备点检结果。',
        Icon: 'bi-diagram-3',
        Order: 10,
        Enabled: true,
        Implemented: true,
        AdminOnly: false,
        Kind: 'inspection',
        GroupKo: '연결',
        GroupEn: 'Connection',
        GroupZh: '连接',
        HtmlPath: 'connectivity.html',
        LineHtmlPattern: 'report_{db}.html',
        Features: ['kpi', 'chart', 'filter', 'grid', 'history', 'empty', 'line', 'period'],
        Renderer: 'connectivity'
    }];

    function lang() {
        if (window.PocTracePrefs && typeof PocTracePrefs.getLang === 'function')
            return PocTracePrefs.getLang();
        return document.documentElement.getAttribute('data-lang') || 'ko';
    }

    function pageName() {
        var path = (location.pathname || location.href || '').split('?')[0].split('#')[0];
        var parts = path.split(/[/\\]/);
        return parts[parts.length - 1] || 'index.html';
    }

    function isImplemented(mod) {
        return !!mod && mod.Implemented !== false && mod.Enabled !== false;
    }

    function canonicalId(id) {
        var key = String(id || '').toLowerCase();
        if (key === 'connection') return 'connectivity';
        return key;
    }

    function lineFromPage(page) {
        var match = String(page || '').toLowerCase().match(/^(?:report_(?:progress_)?|connectivity_|example_)([a-z0-9_]+)\.html$/);
        if (!match) return '';
        if (match[1] === 'progress') return '';
        return match[1];
    }

    PT.modules = {
        canonicalId: canonicalId,
        all: function () {
            if (typeof MODULE_REGISTRY !== 'undefined' && Array.isArray(MODULE_REGISTRY) && MODULE_REGISTRY.length)
                return MODULE_REGISTRY.slice();
            return FALLBACK.slice();
        },
        enabled: function () {
            var admin = document.documentElement.getAttribute('data-admin') === '1';
            return this.all().filter(function (mod) {
                if (!isImplemented(mod)) return false;
                if (mod.AdminOnly && !admin) return false;
                return true;
            }).sort(function (a, b) {
                return (a.Order || 0) - (b.Order || 0);
            });
        },
        inspections: function () {
            return this.enabled().filter(function (mod) {
                return String(mod.Kind || '') === 'inspection' && mod.DevOnly !== true;
            });
        },
        byId: function (id) {
            var key = canonicalId(id);
            var list = this.all();
            for (var i = 0; i < list.length; i++) {
                if (canonicalId(list[i].Id) === key)
                    return list[i];
            }
            return null;
        },
        currentId: function () {
            if (typeof ACTIVE_MODULE === 'string' && ACTIVE_MODULE)
                return canonicalId(ACTIVE_MODULE) === 'overview' ? 'overview' : canonicalId(ACTIVE_MODULE);
            if (typeof IS_OVERVIEW !== 'undefined' && IS_OVERVIEW === true)
                return 'overview';
            if (typeof IS_RULES_PAGE !== 'undefined' && IS_RULES_PAGE === true)
                return 'rules';
            if (typeof IS_PROGRESS_PAGE !== 'undefined' && IS_PROGRESS_PAGE === true)
                return 'progress';
            if (typeof IS_SUMMARY !== 'undefined' && IS_SUMMARY === true)
                return 'connectivity';
            var page = pageName().toLowerCase();
            if (page === 'index.html' && (typeof IS_SUMMARY === 'undefined' || IS_SUMMARY !== true))
                return 'overview';
            if (page === 'connectivity.html' || page.indexOf('connectivity_') === 0)
                return 'connectivity';
            if (page === 'example.html' || page.indexOf('example_') === 0) return 'example';
            if (page === 'rules.html') return 'rules';
            if (page === 'progress.html' || page.indexOf('report_progress_') === 0) return 'progress';
            if (page.indexOf('report_') === 0) return 'connectivity';
            return '';
        },
        currentLine: function () {
            if (typeof REPORT_META !== 'undefined' && REPORT_META && REPORT_META.dbName)
                return String(REPORT_META.dbName);
            if (typeof PROGRESS_META !== 'undefined' && PROGRESS_META && PROGRESS_META.dbName && PROGRESS_META.dbName !== 'ALL')
                return String(PROGRESS_META.dbName);
            if (typeof EXAMPLE_META !== 'undefined' && EXAMPLE_META && EXAMPLE_META.dbName && EXAMPLE_META.dbName !== 'ALL')
                return String(EXAMPLE_META.dbName);
            return lineFromPage(pageName());
        },
        hasFeature: function (mod, name) {
            if (!mod) return false;
            var feats = mod.Features || [];
            var key = String(name || '').toLowerCase();
            for (var i = 0; i < feats.length; i++) {
                if (String(feats[i] || '').toLowerCase() === key) return true;
            }
            return false;
        },
        href: function (mod, line) {
            if (!mod) return 'index.html';
            var db = line || this.currentLine();
            if (db && this.hasFeature(mod, 'line') && mod.LineHtmlPattern)
                return String(mod.LineHtmlPattern).replace('{db}', db);
            return mod.HtmlPath || 'index.html';
        },
        pageModule: function (path) {
            var name = String(path || '').split('?')[0].split('/').pop().toLowerCase();
            if (!name) name = 'index.html';
            if (name === 'index.html') {
                if (typeof IS_SUMMARY !== 'undefined' && IS_SUMMARY === true)
                    return this.byId('connectivity');
                return null;
            }
            if (name === 'connectivity.html' || name.indexOf('connectivity_') === 0)
                return this.byId('connectivity');
            if (name === 'example.html' || name.indexOf('example_') === 0)
                return this.byId('example');
            var list = this.all();
            for (var i = 0; i < list.length; i++) {
                var mod = list[i];
                if (String(mod.HtmlPath || '').toLowerCase() === name)
                    return mod;
                var pattern = String(mod.LineHtmlPattern || '');
                if (pattern) {
                    var prefix = pattern.split('{db}')[0].toLowerCase();
                    var suffix = (pattern.split('{db}')[1] || '').toLowerCase();
                    if (name.indexOf('report_progress_') === 0 && prefix === 'report_')
                        continue;
                    if (name.indexOf(prefix) === 0 && name.slice(-suffix.length) === suffix)
                        return mod;
                }
            }
            if (/^report_(?!progress_)/.test(name))
                return this.byId('connectivity');
            return null;
        },
        label: function (mod) {
            if (!mod) return '';
            var code = lang();
            if (code === 'zh') return mod.NameZh || mod.NameKo || mod.Id;
            if (code === 'en') return mod.NameEn || mod.NameKo || mod.Id;
            return mod.NameKo || mod.NameEn || mod.Id;
        },
        description: function (mod) {
            if (!mod) return '';
            var code = lang();
            if (code === 'zh') return mod.DescriptionZh || mod.DescriptionKo || '';
            if (code === 'en') return mod.DescriptionEn || mod.DescriptionKo || '';
            return mod.DescriptionKo || mod.DescriptionEn || '';
        },
        group: function (mod) {
            if (!mod) return '';
            var code = lang();
            if (code === 'zh') return mod.GroupZh || mod.GroupKo || '';
            if (code === 'en') return mod.GroupEn || mod.GroupKo || '';
            return mod.GroupKo || mod.GroupEn || '';
        }
    };
})(window.PocTrace);
