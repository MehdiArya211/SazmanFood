(function () {
    'use strict';
    var pending = false;
    function setStatus(status, message) {
        if (!status) return;
        status.textContent = message || '';
        if (message) status.removeAttribute('hidden');
        else status.setAttribute('hidden', '');
    }
    window.FoodTicketPrint = {
        run: async function (form, ids, button, status, logoutUrl) {
            if (pending || !form || !ids || !ids.length) return;
            pending = true;
            var oldLabel = button.textContent, frame = null, timer = null, completed = false, started = false;
            button.disabled = true;
            button.textContent = 'در حال آماده‌سازی چاپ…';
            setStatus(status, 'لطفاً تا ارسال ژتون به چاپگر صبر کنید.');
            function fail(message) {
                if (completed) return;
                completed = true;
                if (timer) window.clearTimeout(timer);
                if (frame) frame.remove();
                setStatus(status, message);
                button.disabled = false;
                button.textContent = oldLabel;
                pending = false;
            }
            try {
                var data = new FormData(form);
                data.set('foodReserveDetaileIds', ids.join(','));
                var response = await fetch(form.action, {
                    method: 'POST', credentials: 'same-origin', body: data,
                    headers: { 'X-Requested-With': 'XMLHttpRequest' }, cache: 'no-store'
                });
                var html = await response.text();
                if (!response.ok) {
                    var message = '';
                    try { var error = JSON.parse(html); message = error.message || error.Message || ''; } catch (_) { }
                    if (!message && !html.includes('<') && html.length < 1000) message = html;
                    throw new Error(message || 'آماده‌سازی ژتون انجام نشد (کد ' + response.status + '). گزارش خطاهای سامانه را بررسی کنید.');
                }
                var documentToPrint = new DOMParser().parseFromString(html, 'text/html');
                if (!documentToPrint.querySelector('meta[name="food-ticket-document"][content="ready"]'))
                    throw new Error('صفحهٔ ژتون دریافت نشد؛ نشست کاربری یا خطای قالب چاپ را بررسی کنید.');
                var delayElement = documentToPrint.querySelector('meta[name="food-ticket-logout-delay"]');
                var delay = Math.max(0, Math.min(300, Number(delayElement && delayElement.content) || 0));
                // This page controls printing and logout. Do not execute the standalone view's auto-print script.
                documentToPrint.querySelectorAll('script').forEach(function (script) { script.remove(); });
                frame = document.createElement('iframe');
                frame.title = 'چاپ ژتون';
                frame.setAttribute('aria-hidden', 'true');
                frame.style.cssText = 'position:fixed;left:-10000px;top:0;width:320px;height:600px;border:0;pointer-events:none';
                frame.onload = async function () {
                    if (started || completed) return;
                    started = true;
                    try {
                        var printWindow = frame.contentWindow;
                        if (printWindow.document.fonts) await printWindow.document.fonts.ready;
                        function finished() {
                            if (completed) return;
                            completed = true;
                            if (timer) window.clearTimeout(timer);
                            setStatus(status, 'جریان چاپ پایان یافت؛ در حال خروج از سامانه…');
                            window.setTimeout(function () {
                                if (frame) frame.remove();
                                window.location.assign(logoutUrl);
                            }, delay * 1000);
                        }
                        printWindow.addEventListener('afterprint', finished, { once: true });
                        var media = printWindow.matchMedia('print');
                        var enteredPrint = false;
                        media.addEventListener('change', function (event) {
                            if (event.matches) enteredPrint = true;
                            else if (enteredPrint) finished();
                        });
                        timer = window.setTimeout(function () {
                            fail('پاسخ پایان چاپ از مرورگر دریافت نشد. قبل از تلاش دوباره، خروجی چاپگر و فعال بودن چاپ بی‌صدا را بررسی کنید.');
                        }, 120000);
                        setStatus(status, 'در حال چاپ با چاپگر همین دستگاه…');
                        printWindow.focus();
                        printWindow.print();
                    } catch (_) { fail('مرورگر چاپ را شروع نکرد. تنظیم چاپ بی‌صدا و چاپگر پیش‌فرض این دستگاه را بررسی کنید.'); }
                };
                frame.srcdoc = '<!doctype html>' + documentToPrint.documentElement.outerHTML;
                document.body.appendChild(frame);
            } catch (error) {
                fail(error.message || 'ارتباط با سامانه برقرار نشد؛ قبل از تلاش دوباره چاپگر را بررسی کنید.');
            }
        }
    };
})();
