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
    var existingSrc = preview.getAttribute('data-existing-src') || '';
    var existingName = preview.getAttribute('data-existing-name') || '';
    var picker = input.closest('.pp-photo-picker');
    var selectedExtension = '', objectUrl = null, ready = !!existingSrc, submitting = false, usingExisting = !!existingSrc;
    function normalize(value) {
        return value.replace(/[۰-۹]/g, function (n) { return String('۰۱۲۳۴۵۶۷۸۹'.indexOf(n)); })
            .replace(/[٠-٩]/g, function (n) { return String('٠١٢٣٤٥٦٧٨٩'.indexOf(n)); }).trim();
    }
    function setPhotoStatus(text, isError) {
        message.textContent = text || '';
        message.classList.toggle('pp-photo-status-error', !!isError && !!text);
        message.hidden = !text;
        if (picker) picker.classList.toggle('is-invalid', !!isError && !!text);
    }
    function updateName() {
        code.value = normalize(code.value);
        if (usingExisting && existingName) {
            fileName.textContent = existingName;
            return;
        }
        fileName.textContent = /^[0-9]{1,20}$/.test(code.value) && selectedExtension ? code.value + selectedExtension : (existingName || 'کد پرسنلی + پسوند عکس');
    }
    function showExistingPhoto(error) {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = null; selectedExtension = '';
        input.value = ''; input.setCustomValidity('');
        if (existingSrc) {
            usingExisting = true; ready = true;
            preview.onload = null; preview.onerror = null;
            preview.src = existingSrc; preview.hidden = false; placeholder.hidden = true;
            setPhotoStatus(error || 'عکس فعلی شما نمایش داده شده است.', !!error);
        } else {
            usingExisting = false; ready = false;
            preview.removeAttribute('src'); preview.hidden = true; placeholder.hidden = false;
            setPhotoStatus(error || '', !!error);
        }
        updateName();
    }
    function resetPhoto(error) {
        showExistingPhoto(error);
    }
    code.addEventListener('input', updateName);
    code.addEventListener('blur', updateName);
    var minBytes = 30 * 1024;
    var maxBytes = 800 * 1024;
    function isLandscape(width, height) { return width > height; }
    function showSelectedPreview(photo, extensionMatch) {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        ready = false; usingExisting = false;
        selectedExtension = extensionMatch[1].toLowerCase() === 'jpeg' ? '.jpg' : '.' + extensionMatch[1].toLowerCase();
        objectUrl = URL.createObjectURL(photo);
        var currentUrl = objectUrl;
        preview.onload = function () {
            if (currentUrl !== objectUrl) return;
            if (!preview.naturalWidth || !preview.naturalHeight) { resetPhoto('عکس قابل نمایش نیست.'); return; }
            ready = true; preview.hidden = false; placeholder.hidden = true;
            setPhotoStatus('پیش‌نمایش آماده است؛ جهت چهره هنگام ثبت روی سرور بررسی می‌شود.', false);
            updateName();
        };
        preview.onerror = function () { if (currentUrl === objectUrl) resetPhoto('فایل انتخاب‌شده یک عکس قابل نمایش نیست.'); };
        preview.src = currentUrl;
        setPhotoStatus('در حال آماده‌سازی پیش‌نمایش…', false); updateName();
    }
    function rejectIfLandscape(width, height, photo, extensionMatch) {
        if (isLandscape(width, height)) {
            resetPhoto('عکس نباید افقی باشد؛ لطفاً عکس عمودی (پرتره) انتخاب کنید.');
            return true;
        }
        showSelectedPreview(photo, extensionMatch);
        return false;
    }
    input.addEventListener('change', function () {
        var photo = input.files[0];
        if (!photo) { showExistingPhoto(); return; }
        var extension = /\.(jpe?g|png|webp)$/i.exec(photo.name);
        if (!extension) {
            resetPhoto('فقط عکس JPG، PNG یا WebP پذیرفته می‌شود.'); return;
        }
        if (photo.size < minBytes) {
            resetPhoto('حجم عکس کمتر از ۳۰ کیلوبایت است؛ عکس بزرگ‌تری انتخاب کنید.'); return;
        }
        if (photo.size > maxBytes) {
            resetPhoto('حجم عکس بیشتر از ۸۰۰ کیلوبایت است؛ عکس کوچک‌تری انتخاب کنید.'); return;
        }
        setPhotoStatus('در حال بررسی عکس…', false);
        // Phone photos are often stored landscape with EXIF rotation; use oriented size when available.
        if (typeof createImageBitmap === 'function') {
            createImageBitmap(photo, { imageOrientation: 'from-image' }).then(function (bitmap) {
                var width = bitmap.width, height = bitmap.height;
                bitmap.close();
                rejectIfLandscape(width, height, photo, extension);
            }).catch(function () {
                var probe = new Image();
                var probeUrl = URL.createObjectURL(photo);
                probe.onload = function () {
                    URL.revokeObjectURL(probeUrl);
                    rejectIfLandscape(probe.naturalWidth, probe.naturalHeight, photo, extension);
                };
                probe.onerror = function () {
                    URL.revokeObjectURL(probeUrl);
                    resetPhoto('فایل انتخاب‌شده یک عکس قابل نمایش نیست.');
                };
                probe.src = probeUrl;
            });
            return;
        }
        var probe = new Image();
        var probeUrl = URL.createObjectURL(photo);
        probe.onload = function () {
            URL.revokeObjectURL(probeUrl);
            rejectIfLandscape(probe.naturalWidth, probe.naturalHeight, photo, extension);
        };
        probe.onerror = function () {
            URL.revokeObjectURL(probeUrl);
            resetPhoto('فایل انتخاب‌شده یک عکس قابل نمایش نیست.');
        };
        probe.src = probeUrl;
    });
    form.addEventListener('submit', function (event) {
        updateName();
        ['pp-first-name', 'pp-last-name'].forEach(function (id) {
            var field = document.getElementById(id); field.value = field.value.trim();
        });
        if (submitting || !form.reportValidity() || !ready) {
            event.preventDefault();
            if (!ready) setPhotoStatus('ابتدا یک عکس معتبر انتخاب کنید و منتظر نمایش پیش‌نمایش بمانید.', true);
            return;
        }
        submitting = true;
        var button = document.getElementById('pp-submit');
        button.disabled = true; button.textContent = 'در حال ثبت…';
        document.getElementById('pp-save-status').textContent = 'در حال بررسی جهت چهره و ثبت عکس؛ لطفاً صبر کنید.';
    });
    if (existingSrc) {
        preview.hidden = false;
        placeholder.hidden = true;
        ready = true;
        usingExisting = true;
    }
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
    var exportForm = document.getElementById('pp-export-form');
    if (exportForm) {
        var selected = new Set(), tableElement = document.getElementById('pp-records-table');
        var table = tableElement ? $(tableElement).DataTable({
            pageLength: 20, lengthMenu: [10, 20, 50, 100], order: [[6, 'desc']],
            columnDefs: [{ targets: [0, 1, 7], orderable: false, searchable: false }],
            language: { search: 'جست‌وجو در نتایج:', lengthMenu: 'نمایش _MENU_ ردیف',
                info: 'نمایش _START_ تا _END_ از _TOTAL_ پرونده', infoEmpty: 'بدون پرونده',
                infoFiltered: '(از _MAX_ پرونده)', zeroRecords: 'پرونده‌ای یافت نشد',
                paginate: { first: 'ابتدا', last: 'انتها', next: 'بعدی', previous: 'قبلی' } }
        }) : null;
        function boxes(filtered) {
            return table ? Array.from(table.rows(filtered ? {search:'applied'} : {}).nodes())
                .map(function(row){return row.querySelector('.pp-select-row');}).filter(Boolean) : [];
        }
        function refreshSelection() {
            boxes(false).forEach(function(box){box.checked=selected.has(box.value);});
            var visible=boxes(true), count=visible.filter(function(box){return selected.has(box.value);}).length;
            var all=document.getElementById('pp-select-all');
            if(all){all.checked=visible.length>0&&count===visible.length;all.indeterminate=count>0&&count<visible.length;}
            document.getElementById('pp-selection-count').textContent=selected.size+' مورد انتخاب شده';
            exportForm.querySelectorAll('[data-scope="selected"]').forEach(function(button){button.disabled=selected.size===0;});
        }
        if(table){
            tableElement.addEventListener('change',function(event){
                var box=event.target;
                if(box.classList.contains('pp-select-row')){
                    if(box.checked)selected.add(box.value);else selected.delete(box.value);
                }else if(box.id==='pp-select-all'){
                    boxes(true).forEach(function(row){if(box.checked)selected.add(row.value);else selected.delete(row.value);});
                }
                refreshSelection();
            });
            table.on('draw',refreshSelection);
        }
        document.getElementById('pp-clear-selection').onclick=function(){selected.clear();refreshSelection();};
        exportForm.querySelectorAll('[data-export]').forEach(function(button){
            button.onclick=function(){
                var scope=button.dataset.scope;
                if(scope==='selected'&&selected.size===0)return;
                exportForm.elements.scope.value=scope;
                var holder=document.getElementById('pp-export-ids');holder.textContent='';
                if(scope==='selected')selected.forEach(function(id){var input=document.createElement('input');input.type='hidden';input.name='ids';input.value=id;holder.appendChild(input);});
                exportForm.action=button.dataset.export==='photos'?exportForm.dataset.photosUrl:exportForm.dataset.excelUrl;
                exportForm.submit();
            };
        });
        refreshSelection();
    }
})();
