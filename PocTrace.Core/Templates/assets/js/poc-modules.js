'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    var FALLBACK = [{
        Id: 'connection',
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
        HtmlPath: 'index.html',
        LineHtmlPattern: 'report_{db}.html',
        Features: ['kpi', 'chart', 'filter', 'grid', 'history', 'empty', 'line', 'period'],
        Renderer: 'connection'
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

    PT.modules = {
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
                return String(mod.Kind || '') === 'inspection';
            });
        },
        byId: function (id) {
            var key = String(id || '').toLowerCase();
            var list = this.all();
            for (var i = 0; i < list.length; i++) {
                if (String(list[i].Id || '').toLowerCase() === key)
                    return list[i];
            }
            return null;
        },
        currentId: function () {
            if (typeof ACTIVE_MODULE === 'string' && ACTIVE_MODULE)
                return ACTIVE_MODULE;
            if (typeof IS_RULES_PAGE !== 'undefined' && IS_RULES_PAGE === true)
                return 'rules';
            if (typeof IS_PROGRESS_PAGE !== 'undefined' && IS_PROGRESS_PAGE === true)
                return 'progress';
            if (typeof IS_SUMMARY !== 'undefined' && IS_SUMMARY === true)
                return 'connection';
            if (typeof REPORT_DATA !== 'undefined')
                return 'connection';
            var page = pageName().toLowerCase();
            if (page === 'rules.html') return 'rules';
            if (page === 'progress.html' || page.indexOf('report_progress_') === 0) return 'progress';
            return 'connection';
        },
        currentLine: function () {
            if (typeof REPORT_META !== 'undefined' && REPORT_META && REPORT_META.dbName)
                return String(REPORT_META.dbName);
            if (typeof PROGRESS_META !== 'undefined' && PROGRESS_META && PROGRESS_META.dbName && PROGRESS_META.dbName !== 'ALL')
                return String(PROGRESS_META.dbName);
            var page = pageName().toLowerCase();
            var match = page.match(/^report_(?:progress_)?([a-z0-9_]+)\.html$/);
            return match ? match[1] : '';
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
