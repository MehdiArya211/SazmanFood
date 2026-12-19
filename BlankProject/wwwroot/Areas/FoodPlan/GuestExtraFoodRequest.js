var startSubmition = false;

var guestExtraFoodRequest = {
    list: {
        table: null,

        initial: function () {
            this.table = $('#datatables').DataTable({
                drawCallback: function () {
                    $('[data-toggle="tooltip"]').tooltip();
                },
                language: {
                    url: "/assets/datatables/fa-lang.json"
                },
                pagingType: "full_numbers",
                lengthMenu: [
                    [10, 25, 50, -1],
                    [10, 25, 50, "All"]
                ],
                responsive: true,
                ajax: {
                    url: "/FoodPlan/GuestExtraFoodRequest/GetList",
                    type: "POST",
                    dataType: "json",
                    data: function (d) {
                        return $.extend({}, d, guestExtraFoodRequest.filter.collect());
                    }
                },
                columns: [
                    { data: "row", name: "ردیف" },
                    { data: "orgTitle", name: "یگان" },
                    { data: "mealTitle", name: "وعده" },
                    { data: "personalTypeTitle", name: "نوع پرسنل" },
                    { data: "yeganTypeTitle", name: "نوع خدمت" },
                    { data: "fromDateFa", name: "از تاریخ" },
                    { data: "toDateFa", name: "تا تاریخ" },
                    { data: "guestCount", name: "تعداد مهمان" },
                    { data: "extraQuotaCount", name: "تعداد مازاد" },
                    {
                        data: "statusTitle",
                        render: function (data, type, row) {
                            var cls = "text-info";

                            if (row.status == 1)
                                cls = "text-warning";

                            if (row.status == 2)
                                cls = "text-primary";

                            if (row.status == 3)
                                cls = "text-success";

                            if (row.status == 4)
                                cls = "text-warning";

                            if (row.status == 5)
                                cls = "text-danger";

                            var description = "";

                            if (row.status == 4)
                                description = row.returnReason || "";

                            if (row.status == 5)
                                description = row.cancelReason || "";

                            var safeDescription = $("<div>")
                                .text(description)
                                .html()
                                .replace(/"/g, "&quot;");

                            var title = description
                                ? ' title="' + safeDescription + '" data-toggle="tooltip"'
                                : "";

                            return '<span class="' + cls + '"' + title + '>' + data + '</span>';
                        }
                    },
                    {
                        data: "recipientTitle",
                        render: function (data, type, row) {
                            var label = row.status == 4 ? "عودت به: " :
                                row.status == 2 ? "ارسال‌شده به: " :
                                row.status == 3 ? "تأییدکننده: " :
                                row.status == 1 ? "گیرنده: " : "";
                            var value = data || (row.status == 1 ? "هنگام ارسال انتخاب می‌شود" : "تعیین نشده");
                            return label ? $("<div>").text(label + value).html() : "—";
                        }
                    },
                    {
                        data: null,
                        className: "text-left",
                        render: function (data, type, row) {
                            var btns = "";

                            btns += "<a onclick='guestExtraFoodRequest.attachment.load(" + row.id + ")' class='btn btn-simple btn-primary btn-icon' title='الصاقات' data-toggle='tooltip'><i class='material-icons'>attach_file</i></a>";

                            if (row.canEdit) {
                                btns += "<a onclick='guestExtraFoodRequest.edit.loadForm(" + row.id + ")' class='btn btn-simple btn-info btn-icon' title='ویرایش' data-toggle='tooltip'><i class='material-icons'>edit</i></a>";
                            }

                            if (row.canDelete) {
                                btns += "<a onclick='guestExtraFoodRequest.delete.loadForm(" + row.id + ")' class='btn btn-simple btn-danger btn-icon' title='حذف' data-toggle='tooltip'><i class='material-icons'>close</i></a>";
                            }

                            if (row.canSend) {
                                btns += "<a onclick='guestExtraFoodRequest.send.loadForm(" + row.id + ")' class='btn btn-simple btn-warning btn-icon' title='ارسال' data-toggle='tooltip'><i class='material-icons'>send</i></a>";
                            }

                            if (row.canApprove) {
                                btns += "<a onclick='guestExtraFoodRequest.approve.loadForm(" + row.id + ")' class='btn btn-simple btn-success btn-icon' title='تأیید' data-toggle='tooltip'><i class='material-icons'>done_all</i></a>";
                            }

                            if (row.canReturn) {
                                btns += "<a onclick='guestExtraFoodRequest.returnRequest.loadForm(" + row.id + ")' class='btn btn-simple btn-warning btn-icon' title='عودت برای اصلاح' data-toggle='tooltip'><i class='material-icons'>keyboard_return</i></a>";
                            }

                            if (row.canCancel) {
                                btns += "<a onclick='guestExtraFoodRequest.cancelRequest.loadForm(" + row.id + ")' class='btn btn-simple btn-danger btn-icon' title='لغو درخواست' data-toggle='tooltip'><i class='material-icons'>cancel</i></a>";
                            }

                            if (row.canPrintGuest) {
                                if (row.guestPrintMode == null || row.guestPrintMode == 1)
                                    btns += "<a onclick='guestExtraFoodRequest.voucher.codes(" + row.id + ", row)' class='btn btn-simple btn-info btn-icon' title='کد یک‌بارمصرف مهمان' data-toggle='tooltip'><i class='material-icons'>dialpad</i></a>";
                                if (row.guestPrintMode == null && !row.bulkPrinted && row.canPrintBulk)
                                    btns += "<a onclick='guestExtraFoodRequest.voucher.bulk(" + row.id + ")' class='btn btn-simple btn-default btn-icon' title='یک بن جمعی برای همه مهمانان' data-toggle='tooltip'><i class='material-icons'>print</i></a>";
                            }

                            return btns;
                        }
                    }
                ],
                serverSide: false,
                order: [0, "asc"],
                processing: true,
                columnDefs: [{
                    targets: [11],
                    orderable: false
                }]
            });
        },

        reload: function () {
            guestExtraFoodRequest.list.table.ajax.reload(null, false);
        }
    },

    voucher: {
        token: function () { return $("#operation-token-form input[name='__RequestVerificationToken']").val(); },
        escape: function (value) { return $("<div>").text(value == null ? "" : value).html(); },
        print: function (html) {
            var frame = document.createElement('iframe');
            frame.style.cssText = 'position:fixed;width:210mm;height:297mm;left:-10000px;top:-10000px;border:0';
            document.body.appendChild(frame);
            frame.contentDocument.open(); frame.contentDocument.write(html); frame.contentDocument.close();
            setTimeout(function () {
                frame.contentWindow.focus(); frame.contentWindow.print();
                setTimeout(function () { if (frame.parentNode) frame.parentNode.removeChild(frame); }, 30000);
            }, 300);
        },
        codes: function (id, row) {
            $.get('/GuestVoucher/Codes/' + id, function (result) {
                if (!result.status) { showNotification(result.message, 'danger'); return; }
                if (result.codes && result.codes.length) {
                    guestExtraFoodRequest.voucher.showCodes(result, row); return;
                }
                swal({ title: 'صدور کد مهمان', text: 'برای هر مهمان یک کد شش‌رقمی ساخته می‌شود. سپس می‌توانید همهٔ ژتون‌ها را روی کاغذ A4 یا A5 چاپ کنید. بعد از صدور کد، چاپ بن گروهی برای این درخواست ممکن نیست.',
                    type: 'question', showCancelButton: true, confirmButtonText: 'صدور کدها', cancelButtonText: 'انصراف' })
                .then(function (confirm) {
                    if (!confirm || confirm.dismiss || confirm.value === false) return;
                    $.post('/GuestVoucher/Codes/' + id,
                        { __RequestVerificationToken: guestExtraFoodRequest.voucher.token() }, function (created) {
                            if (created.status) {
                                guestExtraFoodRequest.list.reload();
                                guestExtraFoodRequest.voucher.showCodes(created, row);
                            } else showNotification(created.message, 'danger');
                        }).fail(function () { showNotification('صدور کد با خطا همراه بود.', 'danger'); });
                });
            });
        },
        showCodes: function (result, row) {
            var codes = (result.codes || []).filter(function (code) { return /^[0-9]{6}$/.test(code); });
            var list = codes.join(' · ');
            var org = guestExtraFoodRequest.voucher.escape(row && row.orgTitle);
            var meal = guestExtraFoodRequest.voucher.escape(row && row.mealTitle);
            var fromDate = guestExtraFoodRequest.voucher.escape(row && row.fromDateFa);
            var toDate = guestExtraFoodRequest.voucher.escape(row && row.toDateFa);
            var html = '<p>تعداد ژتون: <b>' + codes.length + '</b> — همهٔ کدهای صادرشده در برگه چاپ می‌شوند.</p>' +
                '<div style="margin:12px 0"><label for="guest-voucher-paper">اندازه کاغذ: </label>' +
                '<select id="guest-voucher-paper" class="swal2-select" style="display:inline-block"><option value="A4">A4</option><option value="A5">A5</option></select></div>' +
                '<div dir="ltr" style="max-height:220px;overflow:auto;line-height:2;font-size:16px">' + list + '</div>';
            swal({ title: 'چاپ ژتون‌های مهمان', html: html, type: 'info', showCancelButton: true,
                confirmButtonText: 'چاپ همه ژتون‌ها', cancelButtonText: 'بستن' }).then(function (confirm) {
                if (!confirm || confirm.dismiss || confirm.value === false) return;
                var paper = $('#guest-voucher-paper').val() === 'A4' ? 'A4' : 'A5';
                var cards = codes.map(function (code) {
                    return '<article class="ticket"><h3>ژتون غذای مهمان</h3>' +
                        '<div><b>معاونت / یگان:</b> ' + org + '</div><div><b>وعده:</b> ' + meal + '</div>' +
                        '<div><b>تاریخ:</b> ' + fromDate + (toDate && toDate !== fromDate ? ' تا ' + toDate : '') + '</div>' +
                        '<div class="code" dir="ltr">' + code + '</div><small>هر کد فقط یک بار قابل استفاده است.</small></article>';
                }).join('');
                var printHtml = '<!doctype html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><title>ژتون غذای مهمان</title><style>' +
                    '@page{size:' + paper + ';margin:10mm}*{box-sizing:border-box}body{font-family:Tahoma,Arial,sans-serif;margin:0;color:#111;direction:rtl}' +
                    '.sheet{display:grid;grid-template-columns:' + (paper === 'A4' ? '1fr 1fr' : '1fr') + ';gap:6mm}.ticket{border:1px dashed #555;padding:6mm;text-align:center;break-inside:avoid;min-height:45mm}' +
                    'h3{margin:0 0 4mm;color:#145d4b;font-size:15px}.ticket div{margin:2mm 0;font-size:11px}.code{font-size:25px!important;font-weight:bold;letter-spacing:2px;border:1px solid #333;padding:3mm;margin-top:4mm!important}small{font-size:9px}' +
                    '</style></head><body><main class="sheet">' + cards + '</main></body></html>';
                guestExtraFoodRequest.voucher.print(printHtml);
            });
        },
        bulk: function (id) {
            var html = '<p>یک بن برای کل ظرفیت درخواست چاپ می‌شود و پس از آن صدور کدهای تکی برای این درخواست ممکن نیست.</p>' +
                '<label for="guest-bulk-paper">اندازه کاغذ: </label><select id="guest-bulk-paper" class="swal2-select" style="display:inline-block">' +
                '<option value="A4">A4</option><option value="A5" selected>A5</option></select>';
            swal({ title: 'چاپ بن گروهی', html: html, type: 'warning', showCancelButton: true,
                confirmButtonText: 'چاپ بن گروهی', cancelButtonText: 'انصراف' })
            .then(function (confirm) {
                if (!confirm || confirm.dismiss || confirm.value === false) return;
                var paperSize = $('#guest-bulk-paper').val() === 'A4' ? 'A4' : 'A5';
                $.ajax({ url: '/GuestVoucher/Bulk/' + id, type: 'POST',
                    data: { __RequestVerificationToken: guestExtraFoodRequest.voucher.token(), paperSize: paperSize },
                    success: function (html) { guestExtraFoodRequest.list.reload(); guestExtraFoodRequest.voucher.print(html); },
                    error: function (xhr) { showNotification(xhr.responseJSON && xhr.responseJSON.message || 'بن گروهی چاپ نشد.', 'danger'); }
                });
            });
        }
    },
    form: {
        initial: function () {
            $('.selectpicker').selectpicker('refresh');
            $.material.init();

            guestExtraFoodRequest.datePicker.initial();

            var form = $(".create-form,.edit-form")
                .removeData("validator")
                .removeData("unobtrusiveValidation");

            $.validator.unobtrusive.parse(form);
        }
    },

    datePicker: {
        fromDate: null,
        toDate: null,

        initial: function () {
            if ($('#VueFromDate').length > 0) {
                var from = $('#VueFromDate').data('date') || '';

                this.fromDate = new Vue({
                    el: '#VueFromDate',
                    data: {
                        date: from
                    },
                    components: {
                        DatePicker: VuePersianDatetimePicker
                    },
                    methods: {
                        onClose: function () {
                            guestExtraFoodRequest.datePicker.checkDates();
                        }
                    }
                });
            }

            if ($('#VueToDate').length > 0) {
                var to = $('#VueToDate').data('date') || '';

                this.toDate = new Vue({
                    el: '#VueToDate',
                    data: {
                        date: to
                    },
                    components: {
                        DatePicker: VuePersianDatetimePicker
                    },
                    methods: {
                        onClose: function () {
                            guestExtraFoodRequest.datePicker.checkDates();
                        }
                    }
                });
            }
        },

        checkDates: function () {
            if (!this.fromDate || !this.toDate)
                return;

            var from = this.fromDate.date;
            var to = this.toDate.date;

            if (from && to && from > to) {
                showNotification("تاریخ شروع نمی‌تواند بعد از تاریخ پایان باشد.", "danger");

                $("input[name=FromDate]").val("").prev("input").val("");
                $("input[name=ToDate]").val("").prev("input").val("");

                this.fromDate.date = "";
                this.toDate.date = "";
            }
        }
    },

    filter: {
        initial: function () {
            $('.selectpicker').selectpicker('refresh');
        },

        collect: function () {
            return {
                OrgId: $("#FilterOrgId").val(),
                MealId: $("#FilterMealId").val(),
                PersonalTypeId: $("#FilterPersonalTypeId").val(),
                YeganTypeId: $("#FilterYeganTypeId").val(),
                Status: $("#FilterStatus").val()
            };
        }
    },

    create: {
        loadForm: function () {
            $.get("/FoodPlan/GuestExtraFoodRequest/LoadCreateForm", function (res) {
                $("#modal-form").html(res);
                guestExtraFoodRequest.form.initial();
                modal.open();
            });
        },

        save: function (e) {
            e.preventDefault();

            if (startSubmition)
                return false;

            startSubmition = true;

            var $form = $(".create-form");
            $form.validate();

            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            $.post($form.attr("action"), $form.serialize(), function (res) {
                startSubmition = false;

                if (res.status) {
                    guestExtraFoodRequest.list.reload();
                    modal.close();
                    showNotification(res.message || "اطلاعات با موفقیت ذخیره شد.", "success");
                }
                else {
                    $(".create-form .error").html(res.message);
                    setScrollPosition();
                }
            }).fail(function () {
                startSubmition = false;
                $(".create-form .error").html("ثبت اطلاعات با خطا همراه بود.");
                setScrollPosition();
            });

            return false;
        }
    },

    edit: {
        loadForm: function (id) {
            $.get("/FoodPlan/GuestExtraFoodRequest/LoadEditForm/" + id, function (res) {
                $("#modal-form").html(res);
                guestExtraFoodRequest.form.initial();
                modal.open();
            });
        },

        save: function (e) {
            e.preventDefault();

            if (startSubmition)
                return false;

            startSubmition = true;

            var $form = $(".edit-form");
            $form.validate();

            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            $.post($form.attr("action"), $form.serialize(), function (res) {
                startSubmition = false;

                if (res.status) {
                    guestExtraFoodRequest.list.reload();
                    modal.close();
                    showNotification(res.message || "اطلاعات با موفقیت ویرایش شد.", "success");
                }
                else {
                    $(".edit-form .error").html(res.message);
                    setScrollPosition();
                }
            }).fail(function () {
                startSubmition = false;
                $(".edit-form .error").html("ویرایش اطلاعات با خطا همراه بود.");
                setScrollPosition();
            });

            return false;
        }
    },

    delete: {
        loadForm: function (id) {
            swal({
                title: "آیا مطمئنید؟",
                text: "درخواست حذف می‌شود.",
                type: "warning",
                showCancelButton: true,
                confirmButtonClass: "btn btn-danger",
                cancelButtonClass: "btn btn-default",
                confirmButtonText: "بله، حذف شود",
                cancelButtonText: "لغو",
                buttonsStyling: false
            }).then(function (isConfirm) {
                if (isConfirm)
                    guestExtraFoodRequest.delete.confirm(id);
            });
        },

        confirm: function (id) {
            var token = $("#operation-token-form input[name='__RequestVerificationToken']").val();

            $.post("/FoodPlan/GuestExtraFoodRequest/Delete/" + id, {
                __RequestVerificationToken: token
            }, function (res) {
                if (res.status) {
                    guestExtraFoodRequest.list.reload();
                    swal("حذف شد", res.message, "success");
                }
                else {
                    swal("حذف نشد", res.message, "error");
                }
            });
        }
    },

    send: {
        loadForm: function (id) {
            $.get("/FoodPlan/GuestExtraFoodRequest/LoadSendForm/" + id, function (res) {
                $("#modal-form").html(res);
                modal.open();
            }).fail(function (xhr) {
                var message = xhr.responseJSON && xhr.responseJSON.message
                    ? xhr.responseJSON.message
                    : "فهرست تأییدکنندگان بارگذاری نشد.";
                showNotification(message, "danger");
            });
        },

        save: function (e) {
            e.preventDefault();
            var $form = $(e.currentTarget);
            var $selected = $form.find("input[name='recipientUserId']:checked");

            if ($selected.length !== 1) {
                $form.find(".error").text("برای ارسال، دقیقاً یک تأییدکننده را تیک بزنید.");
                return false;
            }

            if (startSubmition)
                return false;

            startSubmition = true;
            var id = $form.find("input[name='id']").val();
            var data = $form.serialize();
            $form.find("button[type='submit']").prop("disabled", true);

            $.post("/FoodPlan/GuestExtraFoodRequest/Send/" + id, data, function (res) {
                startSubmition = false;
                if (res.status) {
                    guestExtraFoodRequest.list.reload();
                    modal.close();
                    swal("ارسال شد", res.message, "success");
                }
                else {
                    $form.find(".error").text(res.message || "ارسال درخواست انجام نشد.");
                    $form.find("button[type='submit']").prop("disabled", false);
                }
            }).fail(function (xhr) {
                startSubmition = false;
                $form.find(".error").text(xhr.responseJSON && xhr.responseJSON.message
                    ? xhr.responseJSON.message
                    : "ارسال درخواست با خطا همراه بود.");
                $form.find("button[type='submit']").prop("disabled", false);
            });

            return false;
        }
    },

    approve: {
        loadForm: function (id) {
            swal({
                title: "تأیید درخواست",
                text: "بعد از تأیید، الصاقات قابل حذف نخواهد بود.",
                type: "warning",
                showCancelButton: true,
                confirmButtonClass: "btn btn-success",
                cancelButtonClass: "btn btn-default",
                confirmButtonText: "تأیید شود",
                cancelButtonText: "لغو",
                buttonsStyling: false
            }).then(function (isConfirm) {
                if (isConfirm)
                    guestExtraFoodRequest.approve.confirm(id);
            });
        },

        confirm: function (id) {
            var token = $("#operation-token-form input[name='__RequestVerificationToken']").val();

            $.post("/FoodPlan/GuestExtraFoodRequest/Approve/" + id, {
                __RequestVerificationToken: token
            }, function (res) {
                if (res.status) {
                    guestExtraFoodRequest.list.reload();
                    swal("تأیید شد", res.message, "success");
                }
                else {
                    swal("تأیید نشد", res.message, "error");
                }
            });
        }
    },

    returnRequest: {
        loadForm: function (id) {
            var row = guestExtraFoodRequest.list.table.rows().data().toArray().filter(function (x) { return x.id == id; })[0];
            swal({
                title: "عودت درخواست برای اصلاح",
                text: "این درخواست برای اصلاح به " + (row && row.senderFullName ? row.senderFullName : "ارسال‌کنندهٔ درخواست") + " عودت داده می‌شود. دلیل عودت را بنویسید.",
                type: "warning",
                input: "textarea",
                inputPlaceholder: "توضیحات و دلیل عودت...",
                inputAttributes: { maxlength: 1000 },
                showCancelButton: true,
                confirmButtonClass: "btn btn-warning",
                cancelButtonClass: "btn btn-default",
                confirmButtonText: "عودت درخواست",
                cancelButtonText: "انصراف",
                buttonsStyling: false,
                inputValidator: function (value) {
                    return new Promise(function (resolve, reject) {
                        value && value.trim()
                            ? resolve()
                            : reject("ثبت توضیحات عودت الزامی است.");
                    });
                }
            }).then(function (result) {
                var reason = result && result.value !== undefined
                    ? result.value
                    : result;

                if (reason && reason.trim())
                    guestExtraFoodRequest.returnRequest.confirm(id, reason);
            });
        },

        confirm: function (id, reason) {
            var token = $("#operation-token-form input[name='__RequestVerificationToken']").val();

            $.post("/FoodPlan/GuestExtraFoodRequest/Return/" + id, {
                reason: reason,
                __RequestVerificationToken: token
            }, function (res) {
                if (res.status) {
                    guestExtraFoodRequest.list.reload();
                    swal("عودت شد", res.message, "success");
                } else {
                    swal("عودت انجام نشد", res.message, "error");
                }
            });
        }
    },

    cancelRequest: {
        loadForm: function (id) {
            swal({
                title: "لغو درخواست",
                text: "دلیل لغو را وارد کنید. سابقه درخواست حذف نخواهد شد.",
                type: "error",
                input: "textarea",
                inputPlaceholder: "توضیحات و دلیل لغو...",
                inputAttributes: { maxlength: 1000 },
                showCancelButton: true,
                confirmButtonClass: "btn btn-danger",
                cancelButtonClass: "btn btn-default",
                confirmButtonText: "لغو درخواست",
                cancelButtonText: "انصراف",
                buttonsStyling: false,
                inputValidator: function (value) {
                    return new Promise(function (resolve, reject) {
                        value && value.trim()
                            ? resolve()
                            : reject("ثبت توضیحات لغو الزامی است.");
                    });
                }
            }).then(function (result) {
                var reason = result && result.value !== undefined
                    ? result.value
                    : result;

                if (reason && reason.trim())
                    guestExtraFoodRequest.cancelRequest.confirm(id, reason);
            });
        },

        confirm: function (id, reason) {
            var token = $("#operation-token-form input[name='__RequestVerificationToken']").val();

            $.post("/FoodPlan/GuestExtraFoodRequest/Cancel/" + id, {
                reason: reason,
                __RequestVerificationToken: token
            }, function (res) {
                if (res.status) {
                    guestExtraFoodRequest.list.reload();
                    swal("لغو شد", res.message, "success");
                } else {
                    swal("لغو انجام نشد", res.message, "error");
                }
            });
        }
    },

    attachment: {
        load: function (id) {
            $.get("/FoodPlan/GuestExtraFoodRequest/LoadAttachments/" + id, function (res) {
                $("#modal-form").html(res);
                $('.selectpicker').selectpicker('refresh');
                $.material.init();
                $('[data-toggle="tooltip"]').tooltip();
                modal.open();
            });
        },

        save: function (e) {
            e.preventDefault();

            var form = $(".attachment-form")[0];
            var data = new FormData(form);

            $.ajax({
                url: "/FoodPlan/GuestExtraFoodRequest/AddAttachment",
                type: "POST",
                data: data,
                contentType: false,
                processData: false,
                success: function (res) {
                    if (res.status) {
                        var requestId = $("#AttachmentRequestId").val();
                        guestExtraFoodRequest.attachment.load(requestId);
                        guestExtraFoodRequest.list.reload();
                        showNotification(res.message, "success");
                    }
                    else {
                        $(".attachment-form .error").html(res.message);
                    }
                },
                error: function () {
                    $(".attachment-form .error").html("ثبت پیوست با خطا همراه بود.");
                }
            });

            return false;
        },

        delete: function (id) {
            swal({
                title: "حذف پیوست",
                text: "پیوست انتخاب‌شده حذف می‌شود.",
                type: "warning",
                showCancelButton: true,
                confirmButtonClass: "btn btn-danger",
                cancelButtonClass: "btn btn-default",
                confirmButtonText: "حذف شود",
                cancelButtonText: "لغو",
                buttonsStyling: false
            }).then(function (isConfirm) {
                if (isConfirm)
                    guestExtraFoodRequest.attachment.confirmDelete(id);
            });
        },

        confirmDelete: function (id) {
            var token = $("#operation-token-form input[name='__RequestVerificationToken']").val();

            $.post("/FoodPlan/GuestExtraFoodRequest/DeleteAttachment/" + id, {
                __RequestVerificationToken: token
            }, function (res) {
                if (res.status) {
                    var requestId = $("#AttachmentRequestId").val();
                    guestExtraFoodRequest.attachment.load(requestId);
                    guestExtraFoodRequest.list.reload();
                    showNotification(res.message, "success");
                }
                else {
                    swal("حذف نشد", res.message, "error");
                }
            });
        }
    }
};

$(document).ready(function () {
    $(document).on("change", ".guest-approver-option input[name='recipientUserId']", function () {
        var $selected = $(this);
        $(".guest-approver-option input[name='recipientUserId']")
            .not($selected)
            .prop("checked", false)
            .closest(".guest-approver-option")
            .removeClass("is-selected");
        $selected.closest(".guest-approver-option").toggleClass("is-selected", $selected.is(":checked"));
        $(".send-form .error").empty();
    });

    guestExtraFoodRequest.list.initial();
    guestExtraFoodRequest.filter.initial();
});
