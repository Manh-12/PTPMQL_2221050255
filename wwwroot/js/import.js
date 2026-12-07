(function () {
    const status = document.getElementById("importStatus");
    const fileInput = document.querySelector('input[type="file"][name="File"]');
    const fileInfo = document.getElementById("selectedFileInfo");
    let activeRequest = false;

    function showStatus(message, isError) {
        if (!status) {
            return;
        }

        status.textContent = message;
        status.classList.remove("d-none", "alert-success", "alert-danger");
        status.classList.add(isError ? "alert-danger" : "alert-success");
    }

    if (fileInput && fileInfo) {
        fileInput.addEventListener("change", function () {
            const file = fileInput.files && fileInput.files[0];
            fileInfo.textContent = file
                ? file.name + " · " + (file.size / 1024).toFixed(1) + " KB"
                : "";
        });
    }

    document.querySelectorAll("form[data-import-ajax='true']").forEach(function (form) {
        form.addEventListener("submit", async function (event) {
            event.preventDefault();
            if (activeRequest) {
                return;
            }

            activeRequest = true;
            const button = form.querySelector("button[type='submit']");
            const originalText = button ? button.textContent : "";
            if (button) {
                button.disabled = true;
                button.textContent = "Đang xử lý...";
            }

            try {
                const response = await fetch(form.action, {
                    method: "POST",
                    body: new FormData(form),
                    headers: { "X-Requested-With": "XMLHttpRequest" }
                });
                const contentType = response.headers.get("content-type") || "";
                const payload = contentType.includes("application/json")
                    ? await response.json()
                    : null;

                if (!response.ok) {
                    const messages = {
                        401: "Phiên đăng nhập hết hạn. Hãy đăng nhập lại.",
                        403: "Bạn không có quyền thực hiện thao tác này.",
                        404: "Phiên Import không còn tồn tại hoặc đã hết hạn.",
                        500: "Máy chủ gặp lỗi khi xử lý. Dữ liệu chưa được xác nhận là đã nhập."
                    };
                    showStatus(
                        (payload && payload.message) || messages[response.status] || "Yêu cầu không thành công.",
                        true
                    );
                    return;
                }

                if (!payload || !payload.success || !payload.redirectUrl) {
                    showStatus("Máy chủ trả về kết quả không hợp lệ.", true);
                    return;
                }

                window.location.assign(payload.redirectUrl);
            } catch {
                showStatus("Không thể kết nối máy chủ. Hãy kiểm tra kết nối và thử lại.", true);
            } finally {
                activeRequest = false;
                if (button) {
                    button.disabled = false;
                    button.textContent = originalText;
                }
            }
        });
    });
})();
