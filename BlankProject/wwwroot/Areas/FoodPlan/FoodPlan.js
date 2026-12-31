/*breadcrumb*/
var url = window.location.href.toLowerCase();

var breadcrumb = [];
breadcrumb.push({ title: "پنل ادمین", link: "/Admin/Dashboard" });

var startSubmition = false;

var foodPlan = {

    urls: {
        getList: "/FoodPlan/FoodPlan/GetList",
        loadCreateForm: "/FoodPlan/FoodPlan/LoadCreateForm",
        create: "/FoodPlan/FoodPlan/Create",
        loadEditForm: "/FoodPlan/FoodPlan/LoadEditForm/",
        edit: "/FoodPlan/FoodPlan/Edit",
        delete: "/FoodPlan/FoodPlan/Delete/",

        getListFoodPlanDay: "/FoodPlan/FoodPlan/GetListFoodPlanDay/",
        getMealPlanOverview: "/FoodPlan/FoodPlan/GetMealPlanOverview",
        quickCreateFood: "/FoodPlan/FoodPlan/QuickCreateFood",
        updateFoodPlanDayFood: "/FoodPlan/FoodPlan/UpdateFoodPlanDayFood",
        loadCreateFormAddFood: "/FoodPlan/FoodPlan/LoadCreateFormAddFood",
        loadEditFoodPlanDay: "/FoodPlan/FoodPlan/LoadEditFoodPlanDay",
        createAddFood: "/FoodPlan/FoodPlan/CreateAddFood",
        deleteFoodPlanDay: "/FoodPlan/FoodPlan/DeleteFoodPlanDay/"
    },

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
                serverSide: true,
                processing: true,
                order: [[0, "desc"]],
                ajax: {
                    url: foodPlan.urls.getList,
                    type: "POST",
                    dataType: "json",
                    data: function (d) {
                        return $.extend({}, d, filter.collect());
                    }
                },
                columns: [
                    { data: "id", name: "شناسه" },
                    { data: "yearsTitle", name: "سال" },
                    { data: "seasonTitle", name: "فصل" },
                    { data: "organTitle", name: "یگان" },
                    {
                        data: null,
                        className: "text-left",
                        orderable: false,
                        render: function (data, type, row) {
                            return `
                                <a onclick="foodPlan.foodPlanDay.loadForm(${row.id})" class="btn btn-sm btn-primary" title="مدیریت غذاهای روز و وعده" data-toggle="tooltip">
                                    <i class="material-icons">restaurant_menu</i> مدیریت غذاها
                                </a>
                                <a onclick="foodPlan.edit.loadForm(${row.id})" class="btn btn-simple btn-info btn-icon" title="ویرایش" data-toggle="tooltip">
                                    <i class="material-icons">edit</i>
                                </a>
                                <a onclick="foodPlan.delete.loadForm(${row.id})" class="btn btn-simple btn-danger btn-icon" title="حذف" data-toggle="tooltip">
                                    <i class="material-icons">close</i>
                                </a>`;
                        }
                    }
                ],
                columnDefs: [
                    {
                        targets: [3, 4],
                        orderable: false
                    }
                ]
            });
        },

        reload: function () {
            if (foodPlan.list.table) {
                foodPlan.list.table.ajax.reload(function () { }, false);
            }
        }
    },

    form: {
        initial: function () {
            $('#base-modal').removeClass('small-modal');

            $('.selectpicker').selectpicker('refresh');

            if ($.material) {
                $.material.init();
            }
        }
    },

    create: {
        loadForm: function () {
            $.get(foodPlan.urls.loadCreateForm, function (res) {
                $("#modal-form").html(res);

                foodPlan.form.initial();
                modal.open();

                foodPlan.helpers.parseValidation(".create-form");
            });
        },

        save: function (e) {
            e.preventDefault();

            if (startSubmition === true)
                return false;

            startSubmition = true;

            var $form = $(".create-form");

            $form.validate();

            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            var targetUrl = $form.attr("action");
            var data = $form.serialize();

            $.post(targetUrl, data, function (res) {
                startSubmition = false;

                var status = foodPlan.helpers.getStatus(res);
                var message = foodPlan.helpers.getMessage(res);

                if (status) {
                    foodPlan.list.reload();
                    modal.close();

                    swal({
                        title: "ذخیره شد!",
                        text: "برنامه غذایی مورد نظر با موفقیت ذخیره شد",
                        type: "success",
                        confirmButtonClass: "btn btn-success",
                        confirmButtonText: "باشه",
                        buttonsStyling: false
                    });
                }
                else {
                    $(".create-form .error").html(message || "ثبت اطلاعات با خطا همراه بوده است.");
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

    edit: {
        loadForm: function (id) {
            if (!id) {
                showNotification("لطفا ابتدا برنامه غذایی مورد نظر را انتخاب نمایید!", "danger");
                return;
            }

            $.get(foodPlan.urls.loadEditForm + id, function (res) {
                $("#modal-form").html(res);

                foodPlan.form.initial();
                modal.open();

                foodPlan.helpers.parseValidation(".edit-form");
            });
        },

        save: function (e) {
            e.preventDefault();

            if (startSubmition === true)
                return false;

            startSubmition = true;

            var $form = $(".edit-form");

            $form.validate();

            if (!$form.valid()) {
                startSubmition = false;
                return false;
            }

            var targetUrl = $form.attr("action");
            var data = $form.serialize();

            $.post(targetUrl, data, function (res) {
                startSubmition = false;

                var status = foodPlan.helpers.getStatus(res);
                var message = foodPlan.helpers.getMessage(res);

                if (status) {
                    foodPlan.list.reload();
                    modal.close();

                    swal({
                        title: "ویرایش شد!",
                        text: "برنامه غذایی مورد نظر با موفقیت ویرایش شد",
                        type: "success",
                        confirmButtonClass: "btn btn-success",
                        confirmButtonText: "باشه",
                        buttonsStyling: false
                    });
                }
                else {
                    $(".edit-form .error").html(message || "ویرایش اطلاعات با خطا همراه بوده است.");
                    setScrollPosition();
                }
            }).fail(function () {
                startSubmition = false;

                $(".edit-form .error").html("ذخیره اطلاعات با خطا همراه بوده است. مجددا اقدام کنید.");
                setScrollPosition();
            });

            return false;
        }
    },

    delete: {
        loadForm: function (id) {
            if (!id) {
                showNotification("لطفا ابتدا برنامه غذایی مورد نظر را انتخاب نمایید!", "danger");
                return;
            }

            swal({
                title: "آیا مطمئنید؟",
                text: "بعد از حذف، اطلاعات برنامه غذایی قابل برگشت نیست!",
                type: "warning",
                showCancelButton: true,
                confirmButtonClass: "btn btn-danger",
                cancelButtonClass: "btn btn-default",
                confirmButtonText: "بله، حذف شود!",
                cancelButtonText: "لغو",
                buttonsStyling: false
            }).then(function (isConfirm) {
                if (isConfirm) {
                    foodPlan.delete.confirm(id);
                }
            });
        },

        confirm: function (id) {
            $.ajax({
                url: foodPlan.urls.delete + id,
                type: "POST",
                data: {
                    __RequestVerificationToken: foodPlan.helpers.getAntiForgeryToken()
                },
                success: function (res) {
                    var status = foodPlan.helpers.getStatus(res);
                    var message = foodPlan.helpers.getMessage(res);

                    if (status) {
                        foodPlan.list.reload();

                        swal({
                            title: "حذف شد!",
                            text: "برنامه غذایی مورد نظر با موفقیت حذف شد",
                            type: "success",
                            confirmButtonClass: "btn btn-success",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        });
                    }
                    else {
                        swal({
                            title: "حذف نشد!",
                            text: message || "حذف برنامه غذایی انجام نشد.",
                            type: "error",
                            confirmButtonClass: "btn btn-danger",
                            confirmButtonText: "باشه",
                            buttonsStyling: false
                        });
                    }
                },
                error: function () {
                    swal({
                        title: "حذف نشد!",
                        text: "حذف برنامه غذایی با خطا همراه بوده است. مجددا اقدام کنید!",
                        type: "error",
                        confirmButtonClass: "btn btn-danger",
                        confirmButtonText: "باشه",
                        buttonsStyling: false
                    });
                }
            });
        }
    },

    foodPlanDay: {
        overview: [],

        loadForm: function (foodPlanId, selectedDayId, selectedMealId) {
            if (!/^[1-9]\d*$/.test(String(foodPlanId || ""))) {
                showNotification("شناسه برنامه غذایی نامعتبر است؛ برنامه را دوباره انتخاب کنید.", "danger");
                return;
            }

            $.get(foodPlan.urls.loadCreateFormAddFood, { foodPlanId: foodPlanId }, function (res) {
                $("#modal-form").html(res);
                foodPlan.form.initial();

                if (selectedDayId) $("#DayId").selectpicker("val", String(selectedDayId));
                if (selectedMealId) $("#MealId").selectpicker("val", String(selectedMealId));

                modal.open();
                foodPlan.helpers.parseValidation(".food-plan-day-form");
                foodPlan.foodPlanDay.bindForm();
                foodPlan.foodPlanDay.loadOverview();
            }).fail(function (xhr) {
                showNotification(foodPlan.helpers.getMessage(xhr.responseJSON || {}) || "فرم برنامه غذایی بارگذاری نشد. دوباره تلاش کنید.", "danger");
            });
        },

        loadFormEdit: function (foodPlanDayId) {
            var foodPlanId = $(".food-plan-day-form").find("[name=FoodPlanId]").val();
            if (!/^[1-9]\d*$/.test(String(foodPlanId || "")) || !/^[1-9]\d*$/.test(String(foodPlanDayId || ""))) {
                showNotification("اطلاعات وعده غذایی نامعتبر است!", "danger");
                return;
            }

            $.get(foodPlan.urls.loadEditFoodPlanDay, { foodPlanDayId: foodPlanDayId, foodPlanId: foodPlanId }, function (res) {
                $("#modal-form").html(res);
                foodPlan.form.initial();
                modal.open();
                foodPlan.helpers.parseValidation(".food-plan-day-form");
                foodPlan.foodPlanDay.bindForm();
                foodPlan.foodPlanDay.loadOverview();
            }).fail(function (xhr) {
                showNotification(foodPlan.helpers.getMessage(xhr.responseJSON || {}) || "اطلاعات غذا برای ویرایش بارگذاری نشد.", "danger");
            });
        },

        bindForm: function () {
            $("#meal-entry-cancel").off("click").on("click", function () {
                var planId = $("#FoodPlanId").val();
                var dayId = $("#DayId").val();
                var mealId = $("#MealId").val();
                foodPlan.foodPlanDay.loadForm(planId, dayId, mealId);
            });

            $("#quick-food-toggle").off("click").on("click", function () {
                var $panel = $("#quick-food-form");
                var willOpen = !$panel.is(":visible");
                $panel.stop(true, true).slideToggle(160);
                $(this).attr("aria-expanded", willOpen ? "true" : "false");
                if (willOpen) $("#QuickFoodTitle").trigger("focus");
            });

            $("#overview-day-filter, #overview-meal-filter").off("change").on("change", function () {
                foodPlan.foodPlanDay.renderOverview();
            });

            $("#meal-overview-grid").off(".inlineFood")
                .on("click.inlineFood", ".meal-inline-edit-button", function () {
                    foodPlan.foodPlanDay.openInlineEditor($(this).closest(".meal-slot-food"));
                })
                .on("click.inlineFood", ".meal-inline-cancel", function () {
                    var $row = $(this).closest(".meal-slot-food");
                    foodPlan.foodPlanDay.closeInlineEditor($row);
                })
                .on("submit.inlineFood", ".meal-inline-editor", function (e) {
                    e.preventDefault();
                    foodPlan.foodPlanDay.saveInlineEditor($(this));
                });

            $("#quick-food-form").off("submit").on("submit", function (e) {
                e.preventDefault();
                foodPlan.foodPlanDay.createQuickFood($(this));
            });
        },

        loadOverview: function () {
            var planId = $("#FoodPlanId").val();
            if (!planId) return;

            $("#meal-overview-status").text("در حال دریافت برنامه…").show();
            $("#meal-overview-grid").empty();

            $.get(foodPlan.urls.getMealPlanOverview, { id: planId }, function (rows) {
                foodPlan.foodPlanDay.overview = rows || [];
                foodPlan.foodPlanDay.fillOverviewFilters();
                foodPlan.foodPlanDay.renderOverview();
            }).fail(function () {
                $("#meal-overview-status").text("بارگذاری فهرست روزها و وعده‌ها ناموفق بود. صفحه را تازه‌سازی کنید.");
            });
        },

        fillOverviewFilters: function () {
            var $day = $("#overview-day-filter");
            var $meal = $("#overview-meal-filter");
            var selectedDay = $day.val();
            var selectedMeal = $meal.val();

            $day.find("option:not(:first)").remove();
            $meal.find("option:not(:first)").remove();

            var days = {};
            var meals = {};
            foodPlan.foodPlanDay.overview.forEach(function (slot) {
                days[slot.dayId] = slot.dayName;
                meals[slot.mealId] = slot.mealName;
            });

            Object.keys(days).forEach(function (id) {
                $day.append(new Option(days[id], id));
            });
            Object.keys(meals).forEach(function (id) {
                $meal.append(new Option(meals[id], id));
            });

            if (selectedDay && days[selectedDay]) $day.val(selectedDay);
            if (selectedMeal && meals[selectedMeal]) $meal.val(selectedMeal);
        },

        renderOverview: function () {
            var dayFilter = $("#overview-day-filter").val();
            var mealFilter = $("#overview-meal-filter").val();
            var rows = foodPlan.foodPlanDay.overview.filter(function (slot) {
                return (!dayFilter || String(slot.dayId) === String(dayFilter)) &&
                    (!mealFilter || String(slot.mealId) === String(mealFilter));
            });

            var visibleSlots = rows.filter(function (slot) {
                return slot.foods && slot.foods.length > 0;
            });
            var registeredCount = visibleSlots.reduce(function (sum, slot) {
                return sum + slot.count;
            }, 0);

            $("#meal-overview-status").text(
                dayFilter || mealFilter
                    ? "در این فیلتر " + registeredCount + " گزینه غذا ثبت شده است."
                    : "در این برنامه " + registeredCount + " گزینه غذا در " + visibleSlots.length + " روز/وعده ثبت شده است."
            ).toggle(visibleSlots.length === 0);

            if (visibleSlots.length === 0) {
                $("#meal-overview-grid").html('<div class="meal-empty">برای این روز و وعده هنوز غذایی ثبت نشده است. از فرم بالا اضافه کن.</div>');
                return;
            }

            var html = visibleSlots.map(function (slot) {
                var foods = slot.foods.map(function (food) {
                    var extras = [];
                    if (food.foodId) extras.push("شناسه غذا: " + food.foodId);
                    if (food.dessertTitle && food.dessertTitle !== "-") extras.push("دسر: " + food.dessertTitle);
                    if (food.sideDishTitle && food.sideDishTitle !== "-") extras.push("دورچین: " + food.sideDishTitle);
                    if (food.count !== null && food.count !== undefined) extras.push("تعداد پخت: " + food.count);
                    return '<div class="meal-slot-food" data-row-id="' + (/^[1-9]\d*$/.test(String(food.id)) ? String(food.id) : "") +
                        '" data-food-id="' + (/^[1-9]\d*$/.test(String(food.foodId)) ? String(food.foodId) : "") + '">' +
                        '<div class="meal-slot-details"><strong class="meal-food-title">' + foodPlan.foodPlanDay.escapeHtml(food.foodTitle || "نامشخص") + '</strong>' +
                        (extras.length ? '<small>' + foodPlan.foodPlanDay.escapeHtml(extras.join(" · ")) + '</small>' : '') +
                        '</div><div class="meal-slot-actions">' +
                        '<button type="button" class="btn btn-simple meal-inline-edit-button" title="ویرایش درجا نام غذا"><i class="material-icons">edit</i> ویرایش درجا</button>' +
                        '<button type="button" class="btn btn-simple btn-info btn-icon" title="ویرایش کامل ردیف" onclick="foodPlan.foodPlanDay.loadFormEdit(' + food.id + ')"><i class="material-icons">edit</i></button>' +
                        '<button type="button" class="btn btn-simple btn-danger btn-icon" title="حذف از برنامه" onclick="foodPlan.foodPlanDay.delete.loadForm(' + food.id + ')"><i class="material-icons">delete</i></button>' +
                        '</div></div>';
                }).join("");

                return '<article class="meal-slot-card">' +
                    '<header class="meal-slot-header"><span class="meal-slot-title">' +
                    foodPlan.foodPlanDay.escapeHtml(slot.dayName) + ' · ' + foodPlan.foodPlanDay.escapeHtml(slot.mealName) +
                    '</span><span class="meal-slot-count">' + slot.count + ' گزینه</span></header>' +
                    foods + '</article>';
            }).join("");

            $("#meal-overview-grid").html(html);
        },

        openInlineEditor: function ($row) {
            if ($row.find(".meal-inline-editor").length) return;
            var rowId = $row.attr("data-row-id");
            var foodId = $row.attr("data-food-id");
            if (!/^[1-9]\d*$/.test(rowId || "") || !/^[1-9]\d*$/.test(foodId || "")) {
                showNotification("شناسه غذا معتبر نیست؛ برنامه را دوباره باز کنید.", "danger");
                return;
            }

            var $editor = $('<form class="meal-inline-editor"></form>');
            var inputId = "inline-food-title-" + rowId;
            var previousTitle = $row.find(".meal-food-title").text();
            var $input = $('<input type="text" class="form-control meal-inline-title" maxlength="150" required autocomplete="off">')
                .attr("id", inputId).val(previousTitle);
            $editor.data("previousTitle", previousTitle);
            $editor.append($('<label></label>').attr("for", inputId).text("عنوان غذا"), $input,
                $('<div class="meal-inline-warning"></div>').text("شناسه غذای در حال ویرایش: " + foodId + "؛ غذاهای هم‌نام با شناسه دیگر تغییر نمی‌کنند."),
                '<div class="meal-inline-warning">شناسه غذا و رزروها تغییر نمی‌کند. عنوان جدید در همه برنامه‌ها، رزروها و گزارش‌های قبلی و آینده که از همین غذا استفاده می‌کنند نمایش داده می‌شود.</div>' +
                '<label class="meal-inline-confirm-label"><input type="checkbox" class="meal-inline-confirm"> تغییر عنوان در همه محل‌های استفاده از این غذا را تأیید می‌کنم.</label>' +
                '<div class="meal-inline-actions"><button type="submit" class="btn btn-success btn-sm">ذخیره عنوان</button>' +
                '<button type="button" class="btn btn-default btn-sm meal-inline-cancel">انصراف</button></div>' +
                '<div class="meal-inline-error text-danger" role="alert"></div>');
            $row.find(".meal-slot-actions").hide();
            $row.append($editor);
            $input.trigger("focus");
        },

        closeInlineEditor: function ($row) {
            $row.find(".meal-inline-editor").remove();
            $row.find(".meal-slot-actions").show();
        },

        saveInlineEditor: function ($editor) {
            if ($editor.data("saving")) return;
            var $row = $editor.closest(".meal-slot-food");
            var $planForm = $(".food-plan-day-form");
            var planId = $planForm.find("[name=FoodPlanId]").val();
            var rowId = $row.attr("data-row-id");
            var foodId = $row.attr("data-food-id");
            var previousTitle = $editor.data("previousTitle");
            var title = String($editor.find(".meal-inline-title").val() || "").trim();
            var confirmed = $editor.find(".meal-inline-confirm").prop("checked") === true;
            var $error = $editor.find(".meal-inline-error");
            var token = foodPlan.helpers.getAntiForgeryToken();

            if (![planId, rowId, foodId].every(function (id) {
                return /^[1-9]\d*$/.test(String(id || ""));
            }) || !token || typeof previousTitle !== "string") {
                $error.text("شناسه یا عنوان قبلی غذا معتبر نیست؛ برنامه را دوباره باز کنید.");
                return;
            }
            if (!title || title.length > 150) {
                $error.text("عنوان غذا را وارد کنید (حداکثر ۱۵۰ کاراکتر).");
                return;
            }
            if (title === previousTitle) {
                foodPlan.foodPlanDay.closeInlineEditor($row);
                return;
            }
            if (!confirmed) {
                $error.text("تغییر عنوان در همه محل‌های استفاده از این غذا را تأیید کنید.");
                return;
            }

            $editor.data("saving", true);
            $editor.find("button, input").prop("disabled", true);
            $error.empty();
            $.post(foodPlan.urls.updateFoodPlanDayFood, {
                foodPlanId: planId,
                foodPlanDayId: rowId,
                foodId: foodId,
                title: title,
                previousTitle: previousTitle,
                confirmSharedTitleChange: true,
                __RequestVerificationToken: token
            }, function (res) {
                if (!foodPlan.helpers.getStatus(res || {})) {
                    $error.text(foodPlan.helpers.getMessage(res || {}) || "ویرایش عنوان انجام نشد.");
                    return;
                }
                if ($(".food-plan-day-form")[0] !== $planForm[0]) return;

                var savedTitle = res.foodTitle || res.FoodTitle || title;
                // همه ردیف‌های دارای همین شناسه باید عنوان مشترک جدید را نشان دهند.
                foodPlan.foodPlanDay.overview.forEach(function (slot) {
                    slot.foods.forEach(function (food) {
                        if (String(food.foodId) === foodId) food.foodTitle = savedTitle;
                    });
                });
                $("#meal-overview-grid .meal-slot-food").filter(function () {
                    return $(this).attr("data-food-id") === foodId;
                }).find(".meal-food-title").text(savedTitle);
                if ($.contains(document, $row[0])) foodPlan.foodPlanDay.closeInlineEditor($row);

                // بدون تغییر مقدار انتخاب‌شده، نام گزینه در فرم کامل هم به‌روز شود.
                var $select = $("#FoodId");
                $select.find("option").filter(function () {
                    return String(this.value) === foodId;
                }).text(foodPlan.foodPlanDay.foodOptionLabel(savedTitle, foodId));
                $select.selectpicker("refresh");
                showNotification(foodPlan.helpers.getMessage(res) || "عنوان غذا با حفظ رزروها تغییر کرد.", "success");
            }).fail(function (xhr) {
                $error.text(foodPlan.helpers.getMessage(xhr.responseJSON || {}) || "ارتباط با سرور برقرار نشد؛ دوباره تلاش کنید.");
            }).always(function () {
                $editor.data("saving", false);
                $editor.find("button, input").prop("disabled", false);
            });
        },

        foodOptionLabel: function (title, foodId) {
            return String(title || "") + " (شناسه " + String(foodId) + ")";
        },

        escapeHtml: function (value) {
            return $("<div>").text(value == null ? "" : String(value)).html();
        },

        createQuickFood: function ($form) {
            var $button = $form.find("button[type=submit]");
            var original = $button.html();
            $button.prop("disabled", true).text("در حال ذخیره…");

            $.post($form.attr("action"), $form.serialize(), function (res) {
                $button.prop("disabled", false).html(original);
                var status = foodPlan.helpers.getStatus(res);
                if (!status) {
                    $form.find(".quick-food-message").css("color", "#c0392b").text(
                        foodPlan.helpers.getMessage(res) || "غذا ذخیره نشد."
                    );
                    return;
                }

                var food = res.food || res.Food;
                if (!food) {
                    $form.find(".quick-food-message").css("color", "#c0392b").text("غذا ذخیره شد، اما اطلاعات انتخاب آن برنگشت. برنامه را یک‌بار تازه‌سازی کن.");
                    return;
                }
                var typeId = Number(food.foodTypesId || food.FoodTypesId);
                var foodId = food.id || food.Id;
                var foodTitle = food.title || food.Title;
                var selector = typeId === 3 ? "#FoodId" : typeId === 2 ? "#FoodDesserId" : "#FoodDorchinId";
                var $select = $(selector);
                var optionExists = $select.find("option").filter(function () {
                    return String($(this).val()) === String(foodId);
                }).length > 0;

                if (!optionExists)
                    $select.append(new Option(foodPlan.foodPlanDay.foodOptionLabel(foodTitle, foodId), foodId, true, true));

                $select.selectpicker("refresh");
                $select.selectpicker("val", String(foodId));
                $form.find(".quick-food-message").css("color", "#168c78").text(
                    foodPlan.helpers.getMessage(res) || "غذا تعریف شد و انتخاب گردید."
                );
                $("#QuickFoodTitle").val("").trigger("focus");
            }).fail(function (xhr) {
                $button.prop("disabled", false).html(original);
                var message = xhr.responseJSON && (xhr.responseJSON.message || xhr.responseJSON.Message);
                $form.find(".quick-food-message").css("color", "#c0392b").text(message || "تعریف غذا ناموفق بود.");
            });
        },

        save: function (e) {
            e.preventDefault();
            if (startSubmition) return false;

            var $form = $(e.currentTarget);
            $form.validate();
            if (!$form.valid()) return false;

            var dayId = $form.find("[name=DayId]").val();
            var mealId = $form.find("[name=MealId]").val();
            var planId = $form.find("[name=FoodPlanId]").val();
            var rowId = $form.find("[name=FoodPlanDayId]").val();
            if (!/^[1-9]\d*$/.test(String(planId || "")) ||
                !/^(0|[1-9]\d*)$/.test(String(rowId == null ? "" : rowId))) {
                $form.find(".error").text("شناسه برنامه یا ردیف غذا دریافت نشد؛ پنجره را دوباره باز کنید.");
                return false;
            }
            startSubmition = true;
            var $button = $form.find("#meal-entry-submit");
            $button.prop("disabled", true);

            $.post($form.attr("action"), $form.serialize(), function (res) {
                startSubmition = false;
                $button.prop("disabled", false);

                if (foodPlan.helpers.getStatus(res)) {
                    foodPlan.foodPlanDay.loadForm(planId, dayId, mealId);
                    showNotification(foodPlan.helpers.getMessage(res) || "غذا به برنامه اضافه شد.", "success");
                } else {
                    $form.find(".error").text(foodPlan.helpers.getMessage(res) || "ثبت غذا انجام نشد.");
                }
            }).fail(function (xhr) {
                startSubmition = false;
                $button.prop("disabled", false);
                $form.find(".error").text(foodPlan.helpers.getMessage(xhr.responseJSON || {}) || "ذخیره غذا ناموفق بود. اطلاعات را بررسی و دوباره تلاش کن.");
            });

            return false;
        },

        delete: {
            loadForm: function (id) {
                if (!id) {
                    showNotification("شناسه ردیف غذا معتبر نیست.", "danger");
                    return;
                }

                swal({
                    title: "حذف غذا از برنامه؟",
                    text: "این غذا از روز و وعده انتخاب‌شده حذف می‌شود.",
                    type: "warning",
                    showCancelButton: true,
                    confirmButtonClass: "btn btn-danger",
                    cancelButtonClass: "btn btn-default",
                    confirmButtonText: "حذف شود",
                    cancelButtonText: "انصراف",
                    buttonsStyling: false
                }).then(function (isConfirm) {
                    if (!isConfirm) return;
                    $.post(foodPlan.urls.deleteFoodPlanDay + id, {
                        __RequestVerificationToken: foodPlan.helpers.getAntiForgeryToken()
                    }, function (res) {
                        if (foodPlan.helpers.getStatus(res)) {
                            foodPlan.foodPlanDay.loadOverview();
                            showNotification(foodPlan.helpers.getMessage(res) || "غذا از برنامه حذف شد.", "success");
                        } else {
                            showNotification(foodPlan.helpers.getMessage(res) || "حذف انجام نشد.", "danger");
                        }
                    }).fail(function () {
                        showNotification("حذف غذا ناموفق بود. دوباره تلاش کن.", "danger");
                    });
                });
            }
        }
    },

    helpers: {
        parseValidation: function (formSelector) {
            var form = $(formSelector)
                .removeData("validator")
                .removeData("unobtrusiveValidation");

            $.validator.unobtrusive.parse(form);
        },

        getStatus: function (res) {
            return res.status === true || res.Status === true;
        },

        getMessage: function (res) {
            return res.message || res.Message;
        },

        getAntiForgeryToken: function () {
            var token = $("input[name='__RequestVerificationToken']").first().val();

            if (token)
                return token;

            return "";
        }
    }
};

//==============================================
// فیلتر جستجو
//==============================================
var filter = {
    initial: function () {
        $('.selectpicker').selectpicker('refresh');
    },

    collect: function () {
        return {
            OrganTitle: $("#FilterOrganTitle").val(),
            YearsId: $("#FilterYearsId").val(),
            SeasonId: $("#FilterSeasonId").val(),
            IsActive: $("#FilterIsActive").val()
        };
    }
};

if (controller === "profile" && action === "edit") {
    breadcrumb.push({ title: "ویرایش پروفایل", link: "#" });
}
else if (controller === "profile" && action === "changepassword") {
    breadcrumb.push({ title: "تغییر کلمه عبور", link: "#" });
}
else if (controller === "profile" && action === "loginlog") {
    breadcrumb.push({ title: "لاگ ورود و خروج", link: "#" });
}
else {
    breadcrumb.push({ title: "برنامه غذایی", link: "#" });

    foodPlan.list.initial();
    filter.initial();
}

// تغییر تصویر کپچا
var changeCaptcha = function () {
    var d = new Date();

    $("#imgcpatcha").attr("src", "/Captcha/CaptchaImage?" + d.getTime());
    $("#captcha").val("");
};