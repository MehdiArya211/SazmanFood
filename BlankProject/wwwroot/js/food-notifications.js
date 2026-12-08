(function ($) {
    'use strict';
    $(function () {
        var host = document.getElementById('food-notification-host');
        if (!host) return;
        var $host = $(host);
        var $modal = $('#food-notification-modal');
        var $ack = $('#fn-modal-ack');
        var currentId = null;
        var isAutomatic = false;
        var loading = false;

        function request(url, method, data) {
            return $.ajax({
                url: url,
                type: method || 'GET',
                data: data || {},
                dataType: 'json',
                cache: false
            });
        }

        function showItem(item, automatic) {
            if (!item) return;
            currentId = item.id;
            isAutomatic = !!automatic;
            $('#fn-modal-title').text(item.title || 'اعلان سامانه');
            $('#fn-modal-body').text(item.body || '');
            $('#fn-modal-date').text(item.createdAtUtc ? new Date(item.createdAtUtc).toLocaleString('fa-IR') : '');
            $('#fn-modal-error').text('').hide();
            if (item.imageUrl) {
                $('#fn-modal-image').attr('src', item.imageUrl).attr('alt', item.imageName || 'تصویر اعلان').show();
                $('#fn-modal-image-link').attr('href', item.imageUrl).show();
            } else {
                $('#fn-modal-image').attr('src', '').hide();
                $('#fn-modal-image-link').attr('href', '#').hide();
            }
            if (item.attachmentUrl) {
                $('#fn-modal-attachment').attr('href', item.attachmentUrl).attr('download', item.attachmentName || '').find('.fn-attachment-name').text(item.attachmentName || 'دانلود فایل پیوست').end().show();
            } else {
                $('#fn-modal-attachment').attr('href', '#').hide();
            }
            $ack.text(item.isRead ? 'بستن' : 'متوجه شدم').data('already-read', !!item.isRead);
            $modal.modal({ backdrop: 'static', keyboard: false, show: true });
        }

        function loadNextUnread() {
            if (loading) return;
            loading = true;
            request($host.data('next-url'), 'GET')
                .done(function (result) {
                    if (result && result.status && result.notification) showItem(result.notification, true);
                })
                .always(function () { loading = false; });
        }

        $(document).on('click', '.fn-open-notification', function () {
            var id = $(this).data('id');
            request($host.data('details-url'), 'GET', { id: id })
                .done(function (result) {
                    if (result && result.status && result.notification) showItem(result.notification, false);
                })
                .fail(function () { window.alert('بارگذاری اعلان انجام نشد. صفحه را تازه‌سازی کنید و دوباره تلاش کنید.'); });
        });

        $ack.on('click', function () {
            if (!currentId) { $modal.modal('hide'); return; }
            if ($ack.data('already-read')) { $modal.modal('hide'); return; }
            var token = $('input[name="__RequestVerificationToken"]').first().val();
            $ack.prop('disabled', true);
            request($host.data('read-url'), 'POST', { id: currentId, __RequestVerificationToken: token })
                .done(function (result) {
                    if (!result || !result.status) return;
                    var wasAutomatic = isAutomatic;
                    $modal.one('hidden.bs.modal', function () {
                        currentId = null;
                        if (wasAutomatic) window.setTimeout(loadNextUnread, 180);
                    }).modal('hide');
                    $('.fn-open-notification[data-id="' + currentId + '"]').closest('.fn-card').removeClass('fn-unread').addClass('fn-read').find('.fn-status').text('خوانده‌شده');
                })
                .fail(function (xhr) {
                    var message = xhr.responseJSON && xhr.responseJSON.message ? xhr.responseJSON.message : 'ثبت مشاهده انجام نشد. اتصال سامانه را بررسی کنید.';
                    $('#fn-modal-error').text(message).show();
                })
                .always(function () { $ack.prop('disabled', false); });
        });

        $(document).on('submit', '.fn-delete-form', function (event) {
            var message = $(this).data('confirm');
            if (message && !window.confirm(message)) event.preventDefault();
        });

        if ($host.data('auto-show') === true || $host.data('auto-show') === 'True' || $host.data('auto-show') === 'true') {
            window.setTimeout(loadNextUnread, 250);
        }
    });
})(jQuery);
