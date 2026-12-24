'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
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

    PT.modules = {
        all: function () {
            return (typeof MODULE_REGISTRY !== 'undefined' && Array.isArray(MODULE_REGISTRY))
                ? MODULE_REGISTRY.slice()
                : [];
        },
        enabled: function () {
            var admin = document.documentElement.getAttribute('data-admin') === '1';
            return this.all().filter(function (mod) {
                if (!mod || mod.Enabled === false) return false;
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
        }
    };
})(window.PocTrace);
