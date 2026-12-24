'use strict';
window.PocTrace = window.PocTrace || {};
(function (PT) {
    PT.shell = {
        mount: function () {
            this.mountInspectionNav();
            this.guardUnknownModule();
        },
        mountInspectionNav: function () {
            var host = document.getElementById('module-nav');
            var item = document.getElementById('module-nav-item');
            if (!host || !PT.modules) return;
            var inspections = PT.modules.inspections();
            // 연결율만 있을 때는 기존 Summary 메뉴를 유지하고 검수 전환줄을 숨긴다.
            if (inspections.length <= 1) {
                if (item) item.hidden = true;
                host.innerHTML = '';
                return;
            }
            var current = PT.modules.currentId();
            if (item) item.hidden = false;
            host.innerHTML = '';
            inspections.forEach(function (mod) {
                var a = document.createElement('a');
                a.className = 'nav-link' + (mod.Id === current ? ' active' : '');
                a.href = mod.HtmlPath || '#';
                a.textContent = PT.modules.label(mod);
                a.title = PT.modules.description(mod);
                host.appendChild(a);
            });
        },
        guardUnknownModule: function () {
            if (!PT.modules) return;
            var id = PT.modules.currentId();
            var known = id === 'connection' || id === 'rules' || id === 'progress';
            if (known) return;
            var mod = PT.modules.byId(id);
            var main = document.getElementById('main-container');
            if (!main) return;
            if (!mod || mod.Enabled === false) {
                if (PT.ui) PT.ui.empty(main);
                return;
            }
            if (mod.AdminOnly && document.documentElement.getAttribute('data-admin') !== '1') {
                main.innerHTML = '<div class="chart-container-wrapper"><h3 class="fw-bold">' +
                    ((typeof T === 'function') ? T('admin_only_page') : 'Admin only') + '</h3></div>';
            }
        }
    };
})(window.PocTrace);
