(function () {
    'use strict';

    function renderIcons() {
        if (window.lucide && typeof window.lucide.createIcons === 'function') {
            window.lucide.createIcons();
        }
    }

    document.addEventListener('DOMContentLoaded', function () {
        renderIcons();

        // ---- Mobile sidebar ----
        var sidebar = document.getElementById('sidebar');
        var overlay = document.getElementById('sidebar-overlay');

        function setSidebar(open) {
            if (!sidebar) return;
            sidebar.classList.toggle('is-open', open);
            if (overlay) overlay.classList.toggle('is-open', open);
            document.body.style.overflow = open ? 'hidden' : '';
        }

        document.querySelectorAll('[data-sidebar-toggle]').forEach(function (button) {
            button.addEventListener('click', function () {
                setSidebar(!sidebar.classList.contains('is-open'));
            });
        });

        [overlay, ...document.querySelectorAll('[data-sidebar-close]')].forEach(function (element) {
            if (element) element.addEventListener('click', function () { setSidebar(false); });
        });

        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape') setSidebar(false);
        });

        // ---- Password visibility ----
        document.querySelectorAll('[data-toggle-password]').forEach(function (button) {
            button.addEventListener('click', function () {
                var input = document.getElementById(button.getAttribute('data-toggle-password'));
                if (!input) return;
                var show = input.type === 'password';
                input.type = show ? 'text' : 'password';
                button.setAttribute('aria-label', show ? 'Hide password' : 'Show password');
                button.innerHTML = show
                    ? '<i data-lucide="eye-off" class="sm"></i>'
                    : '<i data-lucide="eye" class="sm"></i>';
                renderIcons();
            });
        });

        // ---- Toasts ----
        document.querySelectorAll('[data-toast]').forEach(function (toast) {
            window.setTimeout(function () {
                toast.style.transition = 'opacity 200ms ease';
                toast.style.opacity = '0';
                window.setTimeout(function () { toast.remove(); }, 220);
            }, 5000);
        });

        // ---- Confirm dialogs ----
        document.querySelectorAll('form[data-confirm]').forEach(function (form) {
            form.addEventListener('submit', function (event) {
                if (!window.confirm(form.getAttribute('data-confirm'))) {
                    event.preventDefault();
                }
            });
        });
    });
})();
