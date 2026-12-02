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

        // ---- Restaurant website palette and preview ----
        var primaryColor = document.getElementById('PrimaryColor');
        var secondaryColor = document.getElementById('SecondaryColor');
        var restaurantName = document.getElementById('RestaurantName');
        var description = document.getElementById('Description');
        var preview = document.querySelector('[data-website-preview]');
        var previewName = document.querySelector('[data-preview-name]');
        var previewDescription = document.querySelector('[data-preview-description]');
        var palettes = document.querySelectorAll('[data-palette]');
        var heroImageUpload = document.getElementById('HeroImageUpload');
        var heroPreview = document.querySelector('[data-hero-preview]');
        var heroPreviewUrl = null;

        function updateWebsitePreview() {
            if (preview && primaryColor && secondaryColor) {
                preview.style.setProperty('--preview-ink', primaryColor.value);
                preview.style.setProperty('--preview-bg', secondaryColor.value);
            }
            var primaryValue = document.querySelector('[data-color-value="PrimaryColor"]');
            var secondaryValue = document.querySelector('[data-color-value="SecondaryColor"]');
            if (primaryValue && primaryColor) primaryValue.textContent = primaryColor.value.toUpperCase();
            if (secondaryValue && secondaryColor) secondaryValue.textContent = secondaryColor.value.toUpperCase();
            if (previewName && restaurantName) previewName.textContent = restaurantName.value || 'Your restaurant';
            if (previewDescription && description) previewDescription.textContent = description.value || 'Add a short description for your guests.';
            palettes.forEach(function (palette) {
                var selected = primaryColor && secondaryColor
                    && palette.dataset.primary.toLowerCase() === primaryColor.value.toLowerCase()
                    && palette.dataset.secondary.toLowerCase() === secondaryColor.value.toLowerCase();
                palette.classList.toggle('is-selected', selected);
                palette.setAttribute('aria-pressed', selected ? 'true' : 'false');
            });
        }

        palettes.forEach(function (palette) {
            palette.addEventListener('click', function () {
                if (primaryColor) primaryColor.value = palette.dataset.primary;
                if (secondaryColor) secondaryColor.value = palette.dataset.secondary;
                updateWebsitePreview();
            });
        });
        [primaryColor, secondaryColor, restaurantName, description].forEach(function (input) {
            if (input) input.addEventListener('input', updateWebsitePreview);
        });

        if (heroImageUpload && heroPreview) {
            heroImageUpload.addEventListener('change', function () {
                var file = heroImageUpload.files && heroImageUpload.files[0];
                if (!file) return;
                if (heroPreviewUrl) URL.revokeObjectURL(heroPreviewUrl);
                var image = document.createElement('img');
                image.alt = 'Selected restaurant hero photo preview';
                heroPreviewUrl = URL.createObjectURL(file);
                image.src = heroPreviewUrl;
                heroPreview.replaceChildren(image);
            });
        }
        updateWebsitePreview();
    });
})();
