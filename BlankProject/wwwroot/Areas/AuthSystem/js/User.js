/*breadcrumb*/
var url = window.location.href.toLowerCase();

var breadcrumb = [];
breadcrumb.push({ title: "پنل ادمین", link: "/Admin/Dashboard" });




// عملیات مربوط به مدیریت پرسنل
// آیا سابمیت آغاز شده است؟
var startSubmition = false;
var user = {

    // لیست کاربر ها
    list: {

        // آبجکت دیتاتیبل
        table: null,

        // راه اندازی دیتاتیبل
        initial: function () {
            this.table = $('#datatables').DataTable({
                "drawCallback": function (settings) {
                    $('[data-toggle="tooltip"]').tooltip();
                },
                language: {
                    url: "/assets/datatables/fa-lang.json"
                },
                "pagingType": "full_numbers",
                "lengthMenu": [
                    [10, 25, 50, -1],
                    [10, 25, 50, "All"]
                ],
                responsive: true,
                "ajax": {
                    "url": "/AuthSystem/Users/GetList",
                    "type": "POST",
                    "dataType": "json",
                    "data": function (d) {
                        return $.extend({}, d, filter.collect());
                    },
                },
                "columns": [
                    { "data": "id", "name": "شناسه" },
                    { "data": "fullName", "name": "نام کامل" },
                    { "data": "username", "name": "نام کاربری" },
                    { "data": "mobile", "name": "تلفن" },
                    {
                        data: "roleId",
                        render: function (data, type, row) {
                            return row.role;
                        }
                    },
                    {
                        data: "isEnabled",
                        render: function (data, type, row) {
                            var checked = '';
                            if (data) checked = 'checked';
                            return '<label class="toggle for-isEnabled"><input onchange="user.toggleEnable(this, ' + row.id + ')" type="checkbox" ' + checked + '><span class="slider"></span><span class="labels" data-on="فعال" data-off="غیرفعال"></span></label>';
                        }
                    },
                    {
                        data: null,
                        className: "text-left",
                        render: function (data, type, row) {
                            var resetPasswordButton = '';
                            var canResetPassword = $('#datatables').attr('data-can-reset-password') === 'true';
                            var hasPersonnelCode = row.personCode !== null && row.personCode !== undefined && Number(row.personCode) > 0;
                            var usernameCode = String(row.username || '').trim().replace(/[۰-۹٠-٩]/g, function (digit) {
                                var code = digit.charCodeAt(0);
                                return String.fromCharCode(code >= 0x06F0 ? code - 0x06F0 + 48 : code - 0x0660 + 48);
                            });
                            // حساب‌های قدیمی ممکن است کد پرسنلی را فقط در نام کاربری داشته باشند.
                            var parsedUsernameCode = Number(usernameCode);
                            hasPersonnelCode = hasPersonnelCode || (/^\d{1,10}$/.test(usernameCode) && parsedUsernameCode > 0 && parsedUsernameCode <= 2147483647);
                            if (canResetPassword && hasPersonnelCode) {
                                resetPasswordButton = "<a onclick='user.resetPassword.loadForm(" + row.id + ")' class='btn btn-simple btn-warning btn-icon' title='بازنشانی رمز به کد پرسنلی' data-toggle='tooltip'><i class='material-icons'>vpn_key</i></a>";
                            }
                            var btns = "<a onclick='user.edit.loadForm(" + data.id + ")' class='btn btn-simple btn-info btn-icon' title='ویرایش' data-toggle='tooltip'><i class='material-icons'>edit</i></a>"
                                + "<a onclick='user.changePassword.loadForm(" + data.id + ")' class='btn btn-simple btn-primary btn-icon' title='تغییر کلمه عبور' data-toggle='tooltip'><i class='material-icons'>lock</i></a>"
                                + resetPasswordButton
                                + "<a onclick='user.delete.loadForm(" + data.id + ")' class='btn btn-simple btn-danger btn-icon' title='حذف' data-toggle='tooltip'><i class='material-icons'>close</i></a>";

                            return btns;
                        }
                    }
                ],
                "serverSide": "true",
                "order": [0, "desc"],
                "processing": "true",
                'columnDefs': [{
                    'targets': [1, 2, 3, 4, 5], /* column index */
                    'orderable': false, /* true or false */
                }]

            });
        },


        //رفرش کردن دیتا تیبل
        reload: function () {
            user.list.table.ajax.reload(function () {
                //$.material.init();
            }, false);
        }
    },


    // آماده سازی فرم ها
    form: {
        initial: function () {
            $('#base-modal').removeClass('small-modal');
            $('.selectpicker').selectpicker('refresh');
            $.material.init();
        },

    },


    // افزودن پرسنل جدید
    create: {
        // لود کردن فرم افزودن پرسنل جدید
        loadForm: function () {
            $.get("/AuthSystem/users/LoadCreateForm",
                function (res) {
                    $("#modal-form").html(res);
                    user.form.initial();
                    modal.open();



                    /*اعمال ولیدیشن به فرمی که با اجکس لود شده است*/
                    var form = $(".create-form")
                        .removeData("validator")
                        .removeData("unobtrusiveValidation");
                    $.validator.unobtrusive.parse(form);
                });
        },



        // ذخیره اطلاعات پرسنل جدید
        save: function (e) {
            if (startSubmition == true)
                return false;
            startSubmition = true;

            e.preventDefault();
            var targetUrl = $(".create-form").attr("action");

            /*ولیدیت کردن فرم*/
            var $form = $("form");
            $form.validate();
            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            /*جمع آوری دیتای فرم*/
            var data = $(".create-form").serialize();

            /*ثبت فرم با اجکس*/
            $.post(targetUrl,
                data,
                function (res) {
                    startSubmition = false;
                    if (res.status) {
                        user.list.reload();
                        modal.close();
                    }
                    else {
                        $(".create-form .error").html(res.message);
                        setScrollPosition();
                    }
                }).fail(function () {
                    startSubmition = false;
                    $(".create-form .error").html("ذخیره اطلاعات با خطا همراه بوده است. مجددا اقدام کنید.");
                    setScrollPosition();
                });
            return false;
        }
    },


    // ویرایش پرسنل
    edit: {
        // لود کردن فرم ویرایش پرسنل
        loadForm: function (id) {
            $.get("/AuthSystem/users/LoadEditForm/" + id,
                function (res) {
                    $("#modal-form").html(res);
                    user.form.initial();
                    modal.open();

                    /*اعمال ولیدیشن به فرمی که با اجکس لود شده است*/
                    var form = $(".edit-form")
                        .removeData("validator")
                        .removeData("unobtrusiveValidation");
                    $.validator.unobtrusive.parse(form);
                });
        },



        // ذخیره اطلاعات ویرایش شده
        save: function () {
            if (startSubmition == true)
                return false;
            startSubmition = true;

            var targetUrl = $(".edit-form").attr("action");

            /*ولیدیت کردن فرم*/
            var $form = $("form");
            $form.validate();
            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            /*جمع آوری دیتای فرم*/
            var data = $(".edit-form").serialize();

            /*ثبت فرم با اجکس*/
            $.post(targetUrl,
                data,
                function (res) {
                    startSubmition = false;
                    if (res.status) {
                        user.list.reload();
                        modal.close();
                    }
                    else {
                        $(".error").html(res.message);
                        setScrollPosition();
                    }
                }).fail(function () {
                    startSubmition = false;
                    $(".error").html("ذخیره اطلاعات با خطا همراه بوده است. مجددا اقدام کنید.");
                    setScrollPosition();
                });
            return false;
        },

    },


    // نمایش لاگ ورود و خروج
    profileLoginLog: {

        // لیست لاگ لاگین ها
        list: {

            // آبجکت دیتاتیبل
            table: null,

            // راه اندازی دیتاتیبل
            initial: function () {
                this.table = $('#datatables').DataTable({
                    "drawCallback": function (settings) {
                        $('[data-toggle="tooltip"]').tooltip();
                    },
                    language: {
                        url: "/assets/datatables/fa-lang.json"
                    },
                    "pagingType": "full_numbers",
                    "lengthMenu": [
                        [10, 25, 50],
                        [10, 25, 50]
                    ],
                    responsive: true,
                    "ajax": {
                        "url": "/Admin/Profile/GetLoginLog",
                        "type": "POST",
                        "dataType": "json",
                        "data": function (d) {
                            return $.extend({}, d, {
                                "SanadNo": $('#SanadNo').val(),
                            });
                        },
                    },
                    "columns": [
                        { "data": "userIp", "name": "آی پی کاربر" },
                        { "data": "actionName", "name": "نام فعالیت" },
                        {
                            data: "createDate",
                            render: function (data, type, row) {
                                return row.createDateFa;
                            }
                        },
                        {
                            data: "isSuccess",
                            render: function (data, type, row) {
                                var st = '<a class="text-success">موفق</a>';
                                if (!data) st = '<a class="text-danger">ناموفق</a>';
                                return st;
                            }
                        },
                        { "data": "description", "name": "توضیحات" },
                    ],
                    createdRow: (row, data, dataIndex, cells) => {
                        if (data.isExp)
                            $(row).addClass('bg-danger');
                    },
                    "serverSide": "true",
                    "order": [2, "desc"],
                    "processing": "true",
                    'columnDefs': [{
                        'targets': [4], /* column index */
                        'orderable': false, /* true or false */
                    }]

                });
            },



            //رفرش کردن دیتا تیبل
            reload: function (resetPage) {
                if (resetPage != true)
                    resetPage = false;

                user.profileLoginLog.list.table.ajax.reload(function () {
                    //$.material.init();
                }, resetPage);
            }
        },


        filter: {

            initial: _ => {
                user.profileLoginLog.filter.startDate.initial();
                user.profileLoginLog.filter.endDate.initial();
                $('.selectpicker').selectpicker('refresh');
            },


            //جمع آوری داده فیلتر
            collect: _ => {
                var data = {
                    CreateStartDate: $("input[name=FilterCreateStartDate]").val(),
                    CreateEndDate: $("input[name=FilterCreateEndDate]").val(),
                    IsSuccess: $("#FilterIsSuccess").val(),
                }

                return data;
            },


            // تاریخ شروع
            startDate: {

                // آبجکت vue
                obj: null,

                //راه اندازی تقویم تاریخ شروع
                initial: function () {
                    if ($('#VueCreateStartDate').length == 0)
                        return;
                    var sdate = ''; //moment()/*.subtract(7, 'd')*/.format('jYYYY/jMM/jDD');
                    this.obj = new Vue({
                        el: '#VueCreateStartDate',
                        data: {
                            date: sdate
                        },
                        components: {
                            DatePicker: VuePersianDatetimePicker
                        },
                        methods: {
                            onClose: function (x) {
                                filter.checkDates(user.profileLoginLog.filter.startDate, user.profileLoginLog.filter.endDate);
                            }
                        }
                    });
                }
            },


            // تاریخ پایان
            endDate: {
                // آبجکت vue
                obj: null,

                //راه اندازی تقویم تاریخ پایان
                initial: function () {
                    if ($('#VueCreateEndDate').length == 0)
                        return;
                    var edate = ''; // moment().format('jYYYY/jMM/jDD');
                    this.obj = new Vue({
                        el: '#VueCreateEndDate',
                        data: {
                            date: edate
                        },
                        components: {
                            DatePicker: VuePersianDatetimePicker
                        },
                        methods: {
                            onClose: function (x) {
                                filter.checkDates(user.profileLoginLog.filter.startDate, user.profileLoginLog.filter.endDate);
                            }
                        }
                    });
                }
            },


            // بررسی تاریخ شروع و پایان
            checkDates: function (start, end) {
                var sdate = start.obj.date;
                var edate = end.obj.date;
                if (sdate && edate && sdate > edate) {
                    showNotification("تاریخ شروع نمیتواند بعد از تاریخ پایان باشد!", 'danger');
                    $("input[name=FilterCreateStartDate]").val('').prev('input').val('');
                    $("input[name=FilterCreateEndDate]").val('').prev('input').val('');
                }
            },


            // خالی کردن سلکتایز از ایتم انتخاب شده
            clearSelectize: function (el) {
                var $select = $(el).selectize();
                var control = $select[0].selectize;
                control.clear();
                control.renderCache = {};
                control.clearOptions();
                control.refreshOptions(true);
            },
        },
    },


    // ویرایش پروفایل
    editProfile: {
        save: function () {
            if (startSubmition == true)
                return false;
            startSubmition = true;

            var targetUrl = $(".edit-form").attr("action");

            /*ولیدیت کردن فرم*/
            var $form = $("form");
            $form.validate();
            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            /*جمع آوری دیتای فرم*/
            var data = $(".edit-profile-form").serialize();

            /*ثبت فرم با اجکس*/
            $.post(targetUrl,
                data,
                function (res) {
                    startSubmition = false;
                    if (res.status) {
                        $(".success").html('ذخیره تغییرات با موفقیت انجام شد.');
                    }
                    else {
                        $(".error").html(res.message);
                        setScrollPosition();
                    }
                }).fail(function () {
                    startSubmition = false;
                    $(".error").html("ذخیره اطلاعات با خطا همراه بوده است. مجددا اقدام کنید.");
                    setScrollPosition();
                });
            return false;
        }
    },


    // تغییر کلمه عبور کاربر
    profileChangePassword: {
        isPasswordStrength: function (password) {
            password = (password || '').toString().trim().replace(/[۰-۹٠-٩]/g, function (digit) {
                var code = digit.charCodeAt(0);
                return String.fromCharCode(code >= 0x06F0 ? code - 0x06F0 + 48 : code - 0x0660 + 48);
            });

            var rules = [
                { id: '#password-rule-length', valid: password.length >= 8 && password.length <= 50 },
                { id: '#password-rule-lower', valid: /[a-z]/.test(password) },
                { id: '#password-rule-upper', valid: /[A-Z]/.test(password) },
                { id: '#password-rule-number', valid: /[0-9]/.test(password) },
                { id: '#password-rule-special', valid: /[!@%*#?&]/.test(password) }
            ];
            var passed = 0;
            $.each(rules, function (_, rule) {
                var $rule = $(rule.id);
                $rule.toggleClass('is-valid', rule.valid);
                $rule.find('i').toggleClass('fa-check-circle', rule.valid).toggleClass('fa-circle-o', !rule.valid);
                if (rule.valid) passed++;
            });

            var $bar = $('#password-strength-bar');
            var $track = $bar.parent();
            var $label = $('#password-strength-label');
            $bar.css('width', (passed * 20) + '%').toggleClass('is-medium', passed >= 3 && passed < 5).toggleClass('is-strong', passed === 5);
            $track.attr('aria-valuenow', passed);
            $label.text(!password ? 'قدرت رمز' : passed <= 2 ? 'ضعیف' : passed < 5 ? 'متوسط' : 'قوی');
            return passed === rules.length;
        },

        save: function (e) {
            if (startSubmition)
                return false;

            e.preventDefault();
            startSubmition = true;
            var $form = $(".change-pass-form");
            var targetUrl = $form.attr("action");
            var $submitButton = $form.find('button[type="submit"]');
            var originalButtonHtml = $submitButton.html();
            $submitButton.prop("disabled", true).addClass("disabled");

            $form.find(".password-field").each(function () {
                this.value = this.value.trim().replace(/[۰-۹٠-٩]/g, function (digit) {
                    var code = digit.charCodeAt(0);
                    return String.fromCharCode(code >= 0x06F0 ? code - 0x06F0 + 48 : code - 0x0660 + 48);
                });
            });

            $form.validate();
            if (!$form.valid()) {
                startSubmition = false;
                $submitButton.prop("disabled", false).removeClass("disabled");
                return false;
            }

            var captcha = ($('#captcha').val() || '').toString().trim();
            if (!captcha) {
                showNotification('کد امنیتی را وارد کنید!', 'danger');
                startSubmition = false;
                $submitButton.prop("disabled", false).removeClass("disabled");
                return false;
            }

            $.ajax({
                url: targetUrl,
                type: "POST",
                data: $form.serialize(),
                dataType: "json"
            }).done(function (res) {
                    var succeeded = res && (res.status !== undefined ? res.status : res.Status);
                    var responseModel = res && (res.model !== undefined ? res.model : res.Model);
                    changeCaptcha();
                    if (succeeded) {
                        $('.change-password-aler').remove();
                        $('#OldPassword').val('');
                        $('#Password').val('');
                        $('#RePassword').val('');
                        user.profileChangePassword.isPasswordStrength('');
                        $('.password-visibility-toggle').attr('aria-pressed', 'false').each(function () {
                            var target = document.getElementById($(this).attr('data-target'));
                            if (target) target.type = 'password';
                            $(this).attr('aria-label', $(this).attr('data-show-label')).attr('title', 'نمایش کلمه عبور')
                                .find('i').removeClass('fa-eye-slash').addClass('fa-eye');
                        });
                        swal({
                            title: 'تغییر یافت.',
                            text: 'کلمه عبور با موفقیت تغییر یافت.',
                            type: 'success',
                            confirmButtonClass: "btn btn-success",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        }).then(function (isConfirm) {
                            if (responseModel === true)
                                window.location.href = "/ReserveManagment/Reserve";
                        });

                        if (responseModel === true) {
                            setTimeout(() => {
                                window.location.href = "/ReserveManagment/Reserve";
                            }, 3000);
                        }
                    }
                    else {
                        showNotification((res && (res.message || res.Message)) || 'کلمه عبور تغییر نکرد؛ اطلاعات را بررسی کنید.', 'danger');
                    }
                }).fail(function (xhr) {
                    changeCaptcha();
                    var serverMessage = xhr && xhr.responseJSON &&
                        (xhr.responseJSON.message || xhr.responseJSON.Message);
                    showNotification(
                        serverMessage ||
                        (xhr && xhr.status === 400
                            ? 'درخواست تغییر رمز معتبر نیست؛ صفحه را تازه‌سازی کرده و دوباره تلاش کنید.'
                            : 'تغییر کلمه عبور با خطا همراه بوده است!'),
                        'danger'
                    );
                }).always(function () {
                    startSubmition = false;
                    $submitButton.prop("disabled", false).removeClass("disabled").html(originalButtonHtml);
                });
            return false;
        }
    },


    // تغییر کلمه عبور پرسنل
    changePassword: {
        // لود کردن فرم تغییر کلمه عبور
        loadForm: function (id, fullName) {
            $.get("/AuthSystem/users/LoadChangePasswordForm/" + id,
                { FullName: fullName },
                function (res) {
                    $("#modal-form").html(res);
                    $('#base-modal').addClass('small-modal');
                    modal.open();

                    /*اعمال ولیدیشن به فرمی که با اجکس لود شده است*/
                    var form = $(".change-pass-form")
                        .removeData("validator")
                        .removeData("unobtrusiveValidation");
                    $.validator.unobtrusive.parse(form);
                });
        },



        // ذخیره کلمه عبور جدید
        save: function (e) {
            if (startSubmition == true)
                return false;
            startSubmition = true;

            e.preventDefault();
            var targetUrl = $(".change-pass-form").attr("action");

            /*ولیدیت کردن فرم*/
            var $form = $("form");
            $form.validate();
            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            /*جمع آوری دیتای فرم*/
            var data = $(".change-pass-form").serialize();

            /*ثبت فرم با اجکس*/
            $.post(targetUrl,
                data,
                function (res) {
                    startSubmition = false;
                    if (res.status) {
                        modal.close();
                        swal({
                            title: 'تغییر یافت.',
                            text: 'کلمه عبور با موفقیت تغییر یافت.',
                            type: 'success',
                            confirmButtonClass: "btn btn-success",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        });
                    }
                    else {
                        $('.change-pass-form .error').html(res.message);
                    }
                }).fail(function () {
                    startSubmition = false;
                    $('.change-pass-form .error').html('تغییر کلمه عبور با خطا همراه بوده است!');
                });
            return false;
        }
    },


    // ریست کردن کلمه عبور پرسنل
    resetPassword: {
        loadForm: function (id) {
            if (!id)
                showNotification("لطفا ابتدا پرسنل مورد نظر را انتخاب نمایید !");
            else
                swal({
                    title: 'آیا مطمئنید ؟',
                    text: "رمز این کاربر به کد پرسنلی ثبت‌شده برای او تغییر می‌کند و در ورود بعدی باید رمز جدید انتخاب کند.",
                    type: 'warning',
                    showCancelButton: true,
                    confirmButtonClass: 'btn btn-danger',
                    cancelButtonClass: 'btn btn-default',
                    confirmButtonText: 'بله ، ریست شود !',
                    cancelButtonText: 'لغو',
                    buttonsStyling: false
                }).then(function (isConfirm) {
                    if (isConfirm)
                        user.resetPassword.confirm(id);
                });
        },

        confirm: function (id) {
            var token = $('input[name="__RequestVerificationToken"]').first().val();
            $.post("/AuthSystem/users/ResetPassword/" + id,
                { __RequestVerificationToken: token },
                function (res) {
                    if (res.status) {
                        user.list.reload();
                        swal({
                            title: 'رمز بازنشانی شد',
                            text: res.message || 'رمز کاربر به کد پرسنلی بازنشانی شد؛ در ورود بعدی باید رمز را تغییر دهد.',
                            type: 'success',
                            confirmButtonClass: "btn btn-success",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        });
                    }
                    else {
                        swal({
                            title: 'ریست نشد !',
                            text: res.message || res.Message || 'بازنشانی رمز انجام نشد.',
                            type: 'error',
                            confirmButtonClass: "btn btn-danger",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        });
                    }
                }).fail(function (xhr) {
                    var message = xhr && xhr.responseJSON &&
                        (xhr.responseJSON.message || xhr.responseJSON.Message);
                    swal({
                        title: 'ریست نشد !',
                        text: message || 'ریست کلمه عبور با خطا همراه بوده است. صفحه را تازه‌سازی و دوباره تلاش کنید.',
                        type: 'error',
                        confirmButtonClass: "btn btn-danger",
                        confirmButtonText: "باشه",
                        buttonsStyling: false
                    });
                });

        }
    },

    person: {
        findByCode: function () {
            var personCode = $("#PersonCode").val();

            if (!personCode) {
                showNotification("لطفا کد پرسنلی را وارد کنید", "danger");
                return;
            }

            $.get("/AuthSystem/Users/GetPersonByPersonCode?personCode=" + personCode, function (res) {
                if (res.status) {
                    var model = res.model;

                    $("#PersonId").val(model.id);
                    $("#OrganGarrisonId").val(model.organGarrisonId);

                    if ($("#Name").length > 0) {
                        $("#Name").val(model.fullName);
                    }

                    swal({
                        title: "پرسنل یافت شد",
                        text: model.fullName,
                        type: "success",
                        confirmButtonClass: "btn btn-success",
                        confirmButtonText: "باشه",
                        buttonsStyling: false
                    });
                }
                else {
                    $("#PersonId").val("");
                    $("#OrganGarrisonId").val("");

                    showNotification(res.message || "پرسنل مورد نظر یافت نشد", "danger");
                }
            }).fail(function () {
                showNotification("جستجوی پرسنل با خطا همراه بوده است", "danger");
            });
        }
    },
    // حذف پرسنل
    delete: {
        loadForm: function (id) {
            if (!id)
                showNotification("لطفا ابتدا پرسنل مورد نظر را انتخاب نمایید !");
            else
                swal({
                    title: 'آیا مطمئنید ؟',
                    text: "بعد از حذف، اطلاعات پرسنل قابل برگشت نیست!",
                    type: 'warning',
                    showCancelButton: true,
                    confirmButtonClass: 'btn btn-danger',
                    cancelButtonClass: 'btn btn-default',
                    confirmButtonText: 'بله ، حذف شود !',
                    cancelButtonText: 'لغو',
                    buttonsStyling: false
                }).then(function (isConfirm) {
                    if (isConfirm)
                        user.delete.confirm(id);
                });
        },

        confirm: function (id) {
            $.post("/AuthSystem/users/Delete/" + id,
                function (res) {
                    if (res.status) {
                        user.list.reload();
                        swal({
                            title: 'حذف شد !',
                            text: 'پرسنل مورد نظر با موفقیت حذف شد',
                            type: 'success',
                            confirmButtonClass: "btn btn-success",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        });
                    }
                    else {
                        swal({
                            title: 'حذف نشد !',
                            text: res.message,
                            type: 'error',
                            confirmButtonClass: "btn btn-danger",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        });
                    }
                }).fail(function () {
                    swal({
                        title: 'حذف نشد !',
                        text: 'حذف پرسنل با خطا همراه بوده است. مجددا اقدام کنید!',
                        type: 'error',
                        confirmButtonClass: "btn btn-danger",
                        confirmButtonText: "باشه",
                        buttonsStyling: false
                    });
                });

        }

    },


    //تغییر وضعیت فعال بودن یا نبودن کاربر در صفحه ایندکس
    toggleEnable: function (el, id) {
        $.post('/AuthSystem/users/ToggleEnable/' + id, function (res) {
            if (!res.status)
                alert('تغییر وضعیت کاربر با خطا همراه بوده است!');
            //if (res.isEnabled == true)
            //    $(el).removeClass('btn-danger').addClass('btn-success').text('فعال');
            //else
            //    $(el).removeClass('btn-success').addClass('btn-danger').text('غیرفعال');
        })
    }

}

//==============================================
// فیلتر جستجو درخواست ها
//==============================================
var filter = {
    initial: _ => {
        filter.startDate.initial();
        filter.endDate.initial();
        filter.role.initial();

        $('.selectpicker').selectpicker('refresh');
    },



    //جمع آوری داده فیلتر
    collect: _ => {
        var data = {
            StartDate: $("input[name=FilterStartDate]").val(),
            EndDate: $("input[name=FilterEndDate]").val(),
            Name: $("#FilterName").val(),
            Username: $("#FilterUsername").val(),
            Mobile: $("#FilterMobile").val(),
            RoleId: $("#FilterRoleId").val(),
            IsEnabled: $("#FilterIsEnabled").val(),
        }

        return data;
    },


    // تاریخ شروع
    startDate: {

        // آبجکت vue
        obj: null,

        //راه اندازی تقویم تاریخ شروع
        initial: function () {
            if ($('#VueStartDate').length == 0)
                return;
            var sdate = ''; //moment()/*.subtract(7, 'd')*/.format('jYYYY/jMM/jDD');
            this.obj = new Vue({
                el: '#VueStartDate',
                data: {
                    date: sdate
                },
                components: {
                    DatePicker: VuePersianDatetimePicker
                },
                methods: {
                    onClose: function (x) {
                        filter.checkDates(filter.startDate, filter.endDate);
                    }
                }
            });
        }
    },



    // تاریخ پایان
    endDate: {
        // آبجکت vue
        obj: null,

        //راه اندازی تقویم تاریخ پایان
        initial: function () {
            if ($('#VueEndDate').length == 0)
                return;
            var edate = ''; // moment().format('jYYYY/jMM/jDD');
            this.obj = new Vue({
                el: '#VueEndDate',
                data: {
                    date: edate
                },
                components: {
                    DatePicker: VuePersianDatetimePicker
                },
                methods: {
                    onClose: function (x) {
                        filter.checkDates(filter.startDate, filter.endDate);
                    }
                }
            });
        }
    },



    // بررسی تاریخ شروع و پایان
    checkDates: function (start, end) {
        var sdate = start.obj.date;
        var edate = end.obj.date;
        if (sdate && edate && sdate > edate) {
            showNotification("تاریخ شروع نمیتواند بعد از تاریخ پایان باشد!", 'danger');
            $("input[name=FilterStartDate]").val('').prev('input').val('');
            $("input[name=FilterEndDate]").val('').prev('input').val('');
        }
    },



    //نقش ها
    role: {
        initial: _ => {
            if ($('#FilterRoleId').length == 0)
                return;

            var opt = "<option value='' selected>همه</option>"
            $('#FilterRoleId').prepend(opt);
        }
    },



    // خالی کردن سلکتایز از ایتم انتخاب شده
    clearSelectize: function (el) {
        var $select = $(el).selectize();
        var control = $select[0].selectize;
        control.clear();
        control.renderCache = {};
        control.clearOptions();
        control.refreshOptions(true);
    },



}




if (controller == 'profile' && action == 'edit')
    breadcrumb.push({ title: "ویرایش پروفایل", link: "#" });
else if (controller == 'profile' && action == 'changepassword')
    breadcrumb.push({ title: "تغییر کلمه عبور", link: "#" });
else if (controller == 'profile' && action == 'loginlog') {
    breadcrumb.push({ title: "لاگ ورود و خروج", link: "#" });
    user.profileLoginLog.list.initial();
    user.profileLoginLog.filter.initial();
}
else {
    breadcrumb.push({ title: "کاربران", link: "#" });
    user.list.initial();
    filter.initial();
}


// تغییر تصویر کپچا
var changeCaptcha = () => {
    var d = new Date();
    $("#imgcpatcha").attr("src", "/Captcha/CaptchaImage?" + d.getTime());
    $('#captcha').val('');
}
