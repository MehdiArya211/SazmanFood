(function () {
    'use strict';
    var form = document.getElementById('pp-form');
    if (form) {
    var input = document.getElementById('pp-photo');
    var code = document.getElementById('pp-personnel-code');
    var preview = document.getElementById('pp-photo-preview');
    var placeholder = document.getElementById('pp-photo-placeholder');
    var message = document.getElementById('pp-photo-status');
    var fileName = document.getElementById('pp-filename');
    var selectedExtension = '', objectUrl = null, ready = false, submitting = false;
    function normalize(value) {
        return value.replace(/[۰-۹]/g, function (n) { return String('۰۱۲۳۴۵۶۷۸۹'.indexOf(n)); })
            .replace(/[٠-٩]/g, function (n) { return String('٠١٢٣٤٥٦٧٨٩'.indexOf(n)); }).trim();
    }
    function updateName() {
        code.value = normalize(code.value);
        fileName.textContent = /^[0-9]{1,20}$/.test(code.value) && selectedExtension ? code.value + selectedExtension : 'کد پرسنلی + پسوند عکس';
    }
    function resetPhoto(error) {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = null; ready = false; selectedExtension = '';
        preview.removeAttribute('src'); preview.hidden = true; placeholder.hidden = false;
        input.value = ''; input.setCustomValidity('');
        message.textContent = error || ''; updateName();
    }
    code.addEventListener('input', updateName);
    code.addEventListener('blur', updateName);
    input.addEventListener('change', function () {
        var photo = input.files[0];
        if (!photo) { resetPhoto(); return; }
        var extension = /\.(jpe?g|png|webp)$/i.exec(photo.name);
        if (!extension || photo.size <= 0 || photo.size > 5 * 1024 * 1024) {
            resetPhoto('عکس JPG، PNG یا WebP با حجم حداکثر ۵ مگابایت انتخاب کنید.'); return;
        }
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        ready = false;
        selectedExtension = extension[1].toLowerCase() === 'jpeg' ? '.jpg' : '.' + extension[1].toLowerCase();
        objectUrl = URL.createObjectURL(photo);
        var currentUrl = objectUrl;
        preview.onload = function () {
            if (currentUrl !== objectUrl) return;
            if (!preview.naturalWidth || !preview.naturalHeight) { resetPhoto('عکس قابل نمایش نیست.'); return; }
            ready = true; preview.hidden = false; placeholder.hidden = true;
            message.textContent = 'عکس آمادهٔ ثبت است؛ پیش‌نمایش و نام فایل را بررسی کنید.';
            updateName();
        };
        preview.onerror = function () { if (currentUrl === objectUrl) resetPhoto('فایل انتخاب‌شده یک عکس قابل نمایش نیست.'); };
        preview.src = currentUrl;
        message.textContent = 'در حال آماده‌سازی پیش‌نمایش…'; updateName();
    });
    form.addEventListener('submit', function (event) {
        updateName();
        ['pp-first-name', 'pp-last-name'].forEach(function (id) {
            var field = document.getElementById(id); field.value = field.value.trim();
        });
        if (submitting || !form.reportValidity() || !ready) {
            event.preventDefault();
            if (!ready) message.textContent = 'ابتدا یک عکس معتبر انتخاب کنید و منتظر نمایش پیش‌نمایش بمانید.';
            return;
        }
        submitting = true;
        var button = document.getElementById('pp-submit');
        button.disabled = true; button.textContent = 'در حال ثبت…';
        document.getElementById('pp-save-status').textContent = 'لطفاً تا پایان ثبت صبر کنید.';
    });
    updateName();
    }
    document.querySelectorAll('.pp-delete-form').forEach(function (deleteForm) {
        deleteForm.addEventListener('submit', function (event) {
            if (!window.confirm('عکس و پروندهٔ «' + deleteForm.dataset.name + '» حذف شود؟ این کار قابل بازگشت نیست.')) event.preventDefault();
        });
    });
    var dialog = document.getElementById('pp-preview-dialog');
    var fullPhoto = document.getElementById('pp-full-photo');
    document.querySelectorAll('[data-preview]').forEach(function (button) {
        button.addEventListener('click', function () {
            document.getElementById('pp-preview-title').textContent = button.dataset.name;
            fullPhoto.alt = button.dataset.name; fullPhoto.src = button.dataset.preview;
            dialog.showModal();
        });
    });
    document.getElementById('pp-preview-close').addEventListener('click', function () { dialog.close(); });
    dialog.addEventListener('close', function () { fullPhoto.removeAttribute('src'); });
    if (form) {
        window.addEventListener('pagehide', function () { if (objectUrl) URL.revokeObjectURL(objectUrl); });
        window.addEventListener('pageshow', function (event) {
            if (event.persisted) {
                submitting = false;
                var button = document.getElementById('pp-submit');
                button.disabled = false; button.textContent = 'ثبت عکس و اطلاعات';
                document.getElementById('pp-save-status').textContent = '';
                resetPhoto('برای ثبت تازه، عکس را دوباره انتخاب کنید.');
            }
        });
    }
})();
