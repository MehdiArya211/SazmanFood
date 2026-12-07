(function () {
    'use strict';
    var root = document.getElementById('file-manager');
    if (!root) return;
    var input = document.getElementById('fm-file-input');
    var zone = document.getElementById('fm-dropzone');
    var queue = document.getElementById('fm-queue');
    var actions = document.getElementById('fm-upload-actions');
    var uploadButton = document.getElementById('fm-upload-button');
    var cancelButton = document.getElementById('fm-cancel-button');
    var feedback = document.getElementById('fm-feedback');
    var token = document.querySelector('#fm-upload-form input[name="__RequestVerificationToken"]').value;
    var selected = [], busy = false, cancelled = false, currentRequest = null;
    var previewDialog = document.getElementById('fm-preview-dialog');
    var deleteDialog = document.getElementById('fm-delete-dialog');
    var deletingId = null, deleting = false;

    function notice(message, error) {
        feedback.textContent = message;
        feedback.className = 'fm-notice' + (error ? ' fm-error' : '');
        feedback.hidden = false;
    }
    function size(bytes) { return bytes >= 1048576 ? (bytes / 1048576).toFixed(1) + ' MB' : (bytes / 1024).toFixed(1) + ' KB'; }
    function data(values) {
        var form = new FormData();
        form.append('__RequestVerificationToken', token);
        Object.keys(values).forEach(function (key) { form.append(key, values[key]); });
        return form;
    }
    function request(url, form, onProgress) {
        return new Promise(function (resolve, reject) {
            var xhr = new XMLHttpRequest();
            currentRequest = xhr;
            xhr.open('POST', url);
            xhr.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
            if (onProgress) xhr.upload.onprogress = function (event) { if (event.lengthComputable) onProgress(event.loaded / event.total); };
            xhr.onload = function () {
                currentRequest = null;
                var result;
                try { result = JSON.parse(xhr.responseText); }
                catch (_) { reject(new Error('پاسخ سرور معتبر نیست؛ ممکن است نشست شما تمام شده باشد. صفحه را تازه کنید.')); return; }
                if (xhr.status >= 200 && xhr.status < 300) resolve(result);
                else reject(new Error(result.message || result.Message || 'عملیات انجام نشد.'));
            };
            xhr.onerror = function () { currentRequest = null; reject(new Error('ارتباط با سرور قطع شد؛ اتصال شبکه را بررسی کنید.')); };
            xhr.onabort = function () { currentRequest = null; reject(new Error('بارگذاری متوقف شد.')); };
            xhr.send(form);
        });
    }
    function select(files) {
        if (busy) return;
        var incoming = Array.from(files);
        if (selected.length + incoming.length > 10) { notice('در هر نوبت حداکثر ۱۰ فایل انتخاب کنید.', true); return; }
        incoming.forEach(function (file) {
            if (file.size === 0 || file.size > 500 * 1024 * 1024) { notice('فایل «' + file.name + '» خالی یا بزرگ‌تر از ۵۰۰ مگابایت است.', true); return; }
            if (!selected.some(function (item) { return item.file.name === file.name && item.file.size === file.size && item.file.lastModified === file.lastModified; })) selected.push({ file: file });
        });
        input.value = '';
        renderQueue();
    }
    function renderQueue() {
        queue.replaceChildren();
        selected.forEach(function (item) {
            var row = document.createElement('div'); row.className = 'fm-queue-row';
            var name = document.createElement('bdi'); name.className = 'fm-queue-name'; name.textContent = item.file.name;
            var state = document.createElement('span'); state.className = 'fm-queue-state'; state.textContent = size(item.file.size);
            var progress = document.createElement('progress'); progress.max = 100; progress.value = 0;
            progress.setAttribute('aria-label', 'پیشرفت بارگذاری ' + item.file.name);
            row.append(name, state, progress); queue.appendChild(row);
            item.row = row; item.state = state; item.progress = progress;
        });
        actions.hidden = selected.length === 0;
        document.getElementById('fm-selection-summary').textContent = selected.length + ' فایل آمادهٔ بارگذاری';
    }
    input.addEventListener('change', function () { select(input.files); });
    ['dragenter', 'dragover'].forEach(function (event) { zone.addEventListener(event, function (e) { e.preventDefault(); if (!busy) zone.classList.add('is-dragging'); }); });
    ['dragleave', 'drop'].forEach(function (event) { zone.addEventListener(event, function (e) { e.preventDefault(); zone.classList.remove('is-dragging'); }); });
    zone.addEventListener('drop', function (e) { select(e.dataTransfer.files); });
    document.addEventListener('dragover', function (e) { e.preventDefault(); });
    document.addEventListener('drop', function (e) { e.preventDefault(); });

    uploadButton.addEventListener('click', async function () {
        if (busy || deleting || !selected.length) return;
        busy = true; cancelled = false; input.disabled = true; uploadButton.disabled = true;
        cancelButton.textContent = 'توقف بارگذاری';
        var succeeded = 0, failed = 0;
        for (var item of selected) {
            if (cancelled) break;
            var uploadId = null;
            try {
                item.state.textContent = 'در حال آماده‌سازی…';
                var start = await request(root.dataset.start, data({ name: item.file.name, size: item.file.size }));
                uploadId = start.id;
                var chunkBytes = start.chunkBytes;
                for (var offset = 0, index = 0; offset < item.file.size; offset += chunkBytes, index++) {
                    if (cancelled) throw new Error('بارگذاری متوقف شد.');
                    var end = Math.min(offset + chunkBytes, item.file.size);
                    await request(root.dataset.chunk, data({ id: uploadId, index: index, chunk: item.file.slice(offset, end) }), function (ratio) {
                        var percent = Math.floor((offset + (end - offset) * ratio) * 100 / item.file.size);
                        item.progress.value = percent; item.state.textContent = percent + '٪';
                    });
                }
                if (cancelled) throw new Error('بارگذاری متوقف شد.');
                item.state.textContent = 'در حال ذخیره…';
                await request(root.dataset.complete, data({ id: uploadId }));
                uploadId = null;
                item.state.textContent = 'ذخیره شد'; item.progress.value = 100; item.row.classList.add('is-done'); succeeded++;
            } catch (error) {
                failed++; item.state.textContent = error.message; item.row.classList.add('is-error');
                if (uploadId) {
                    try { await request(root.dataset.cancel, data({ id: uploadId })); } catch (_) { /* A later upload removes abandoned chunks older than 24 hours. */ }
                }
            }
        }
        busy = false; input.disabled = false; uploadButton.disabled = false;
        cancelButton.textContent = 'پاک‌کردن انتخاب‌ها';
        if (succeeded) {
            // Do not automatically retry successful files when the batch contains failures.
            selected = selected.filter(function (item) { return !item.row.classList.contains('is-done'); });
            uploadButton.disabled = selected.length === 0;
        }
        notice(cancelled ? 'بارگذاری متوقف شد. ' + succeeded + ' فایل ذخیره شده است.' : succeeded + ' فایل ذخیره شد.' + (failed ? ' ' + failed + ' فایل نیازمند تلاش دوباره است.' : ''), failed > 0);
        if (succeeded && !failed && !cancelled) window.setTimeout(function () { window.location.reload(); }, 900);
        else if (succeeded) {
            var refresh = document.createElement('a'); refresh.href = window.location.href; refresh.textContent = ' نمایش فایل‌های ذخیره‌شده'; feedback.appendChild(refresh);
        }
    });
    cancelButton.addEventListener('click', function () {
        if (busy) { cancelled = true; if (currentRequest) currentRequest.abort(); }
        else { selected = []; renderQueue(); uploadButton.disabled = false; }
    });
    window.addEventListener('beforeunload', function (event) { if (busy) { event.preventDefault(); event.returnValue = ''; } });

    document.querySelectorAll('.fm-preview-button').forEach(function (button) {
        button.addEventListener('click', function () {
            var content = document.getElementById('fm-preview-content');
            content.replaceChildren();
            document.getElementById('fm-preview-title').textContent = button.dataset.name;
            var media = document.createElement(button.dataset.type === 'application/pdf' ? 'iframe' : 'img');
            media.src = button.dataset.url;
            if (media.tagName === 'IMG') media.alt = button.dataset.name;
            else media.title = 'پیش‌نمایش ' + button.dataset.name;
            content.appendChild(media); previewDialog.showModal();
        });
    });
    previewDialog.addEventListener('close', function () { document.getElementById('fm-preview-content').replaceChildren(); });
    document.querySelectorAll('[data-close]').forEach(function (button) { button.addEventListener('click', function () { if (!deleting) button.closest('dialog').close(); }); });
    document.querySelectorAll('.fm-delete-button').forEach(function (button) {
        button.addEventListener('click', function () {
            if (busy) { notice('ابتدا بارگذاری را تمام یا متوقف کنید.', true); return; }
            deletingId = button.dataset.id;
            document.getElementById('fm-delete-name').textContent = button.dataset.name;
            deleteDialog.showModal();
        });
    });
    deleteDialog.addEventListener('cancel', function (event) { if (deleting) event.preventDefault(); });
    document.getElementById('fm-confirm-delete').addEventListener('click', async function () {
        if (deleting || !deletingId) return;
        var button = this; deleting = true; button.disabled = true;
        try { await request(root.dataset.delete, data({ id: deletingId })); window.location.reload(); }
        catch (error) { notice(error.message, true); }
        finally { deleting = false; button.disabled = false; deleteDialog.close(); }
    });
})();
