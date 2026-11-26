$(function () {
    const modalElement = document.getElementById("roleModal");
    if (!modalElement) {
        return;
    }

    const modal = bootstrap.Modal.getOrCreateInstance(modalElement);
    const $modalBody = $("#roleModalBody");

    function showToast(message, isError) {
        const toastElement = document.getElementById("roleToast");
        $("#roleToastMessage").text(message);
        $(toastElement)
            .toggleClass("text-bg-danger", Boolean(isError))
            .toggleClass("text-bg-success", !isError);
        bootstrap.Toast.getOrCreateInstance(toastElement).show();
    }

    function bindValidation() {
        const $form = $modalBody.find("form");
        if ($.validator && $.validator.unobtrusive) {
            $form.removeData("validator");
            $form.removeData("unobtrusiveValidation");
            $.validator.unobtrusive.parse($form);
        }
    }

    function upsertRoleRow(role) {
        let $row = $(`#roleTableBody tr[data-role-id="${role.id}"]`);
        if (!$row.length) {
            $row = $("<tr>").attr("data-role-id", role.id);
            $("<td>", { class: "fw-semibold" }).appendTo($row);
            $("<td>", { class: "text-center" }).appendTo($row);

            const $actions = $("<td>", { class: "text-center" });
            const detailsButton = $("<button>", {
                type: "button",
                class: "btn btn-sm btn-info text-white mb-1",
                text: "Chi tiết",
                "data-role-details-url": `/Role/Details/${encodeURIComponent(role.id)}?modal=true`,
                "data-bs-toggle": "modal",
                "data-bs-target": "#roleModal"
            });
            const editButton = $("<button>", {
                type: "button",
                class: "btn btn-sm btn-warning mb-1",
                text: "Sửa",
                "data-role-edit-url": `/Role/Edit/${encodeURIComponent(role.id)}?modal=true`,
                "data-bs-toggle": "modal",
                "data-bs-target": "#roleModal"
            });
            const $deleteForm = $("<form>", {
                action: `/Role/Delete/${encodeURIComponent(role.id)}`,
                method: "post",
                class: "d-inline role-delete-form"
            }).append(
                $("<input>", {
                    type: "hidden",
                    name: "__RequestVerificationToken",
                    value: $('input[name="__RequestVerificationToken"]').first().val()
                }),
                $("<button>", {
                    type: "submit",
                    class: "btn btn-sm btn-danger mb-1",
                    text: "Xóa"
                })
            );
            $actions.append(detailsButton, " ", editButton, " ", $deleteForm);
            $actions.appendTo($row);

            $row.appendTo($row.closest("tbody").length ? $row.closest("tbody") : $("#roleTableBody"));
        }

        $row.children().eq(0).text(role.name);
        $row.children().eq(1).text(role.userCount);

        if (role.name.toLowerCase() === "administrator") {
            $row.find('[data-role-edit-url], [data-role-details-url=""], .role-delete-form').remove();
        }
    }

    $(document).on("show.bs.modal", "#roleModal", function (event) {
        const $trigger = $(event.relatedTarget);
        const url = $trigger.data("role-create-url")
            || $trigger.data("role-edit-url")
            || $trigger.data("role-details-url")
            || $trigger.data("role-permissions-url");

        if (!url) {
            return;
        }

        $modalBody.html(
            '<div class="d-flex justify-content-center py-4">' +
            '<div class="spinner-border text-primary" role="status">' +
            '<span class="visually-hidden">Đang tải...</span></div></div>'
        );

        $.get(url)
            .done(function (html) {
                $modalBody.html(html);
                bindValidation();
                $modalBody.find("[autofocus]").trigger("focus");
            })
            .fail(function (xhr) {
                $modalBody.html(
                    '<div class="alert alert-danger mb-0" role="alert">' +
                    (xhr.responseJSON?.message || xhr.responseText || "Không tải được biểu mẫu.") +
                    "</div>"
                );
            });
    });

    $(document).on("submit", "#roleForm", function (event) {
        event.preventDefault();

        const form = this;
        const $form = $(form);
        if ($form.data("submitting")) {
            return;
        }

        if ($.validator && !$form.valid()) {
            return;
        }

        $form.data("submitting", true);
        const $button = $form.find('button[type="submit"]').prop("disabled", true);

        $.ajax({
            url: form.action,
            method: "POST",
            data: $form.serialize(),
            headers: { "X-Requested-With": "XMLHttpRequest" }
        }).done(function (result) {
            modal.hide();
            showToast(result.message, false);
            upsertRoleRow(result.role);
        }).fail(function (xhr) {
            if ((xhr.status === 400) && xhr.responseText) {
                $modalBody.html(xhr.responseText);
                bindValidation();
                return;
            }

            showToast(
                xhr.responseJSON?.message ||
                "Không thể lưu Role. Vui lòng thử lại.",
                true
            );
        }).always(function () {
            $form.data("submitting", false);
            $button.prop("disabled", false);
        });
    });

    $(document).on("submit", ".role-delete-form", function (event) {
        event.preventDefault();

        if (!window.confirm("Bạn có chắc muốn xóa Role này?")) {
            return;
        }

        const $form = $(this);
        $.ajax({
            url: $form.attr("action"),
            method: "POST",
            data: $form.serialize(),
            headers: { "X-Requested-With": "XMLHttpRequest" }
        }).done(function (result) {
            showToast(result.message, false);
            const $row = $form.closest("tr");
            $row.remove();
        }).fail(function (xhr) {
            showToast(
                xhr.responseJSON?.message ||
                "Không thể xóa Role.",
                true
            );
        });
    });

    $(document).on("submit", "#rolePermissionsForm", function (event) {
        event.preventDefault();

        const form = this;
        const $form = $(form);
        const $button = $form.find('button[type="submit"]').prop("disabled", true);

        $.ajax({
            url: form.action,
            method: "POST",
            data: $form.serialize(),
            headers: { "X-Requested-With": "XMLHttpRequest" }
        }).done(function (result) {
            modal.hide();
            showToast(result.message, false);
        }).fail(function (xhr) {
            showToast(
                xhr.responseJSON?.message ||
                "Không thể cập nhật quyền cho Role.",
                true
            );
        }).always(function () {
            $button.prop("disabled", false);
        });
    });
});
