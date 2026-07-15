(function () {
    function setState(button, ok) {
        button.classList.remove("copied", "failed");
        button.classList.add(ok ? "copied" : "failed");
        button.setAttribute("aria-label", ok ? "已复制" : "复制失败");
        button.setAttribute("title", ok ? "已复制" : "复制失败");
        setTimeout(function () {
            button.classList.remove("copied", "failed");
            button.setAttribute("aria-label", "复制代码");
            button.setAttribute("title", "复制代码");
        }, 1200);
    }

    function fallback(text) {
        const textarea = document.createElement("textarea");
        textarea.value = text;
        textarea.setAttribute("readonly", "");
        textarea.style.position = "fixed";
        textarea.style.left = "-9999px";
        textarea.style.top = "0";
        document.body.appendChild(textarea);
        textarea.focus();
        textarea.select();
        let ok = false;
        try {
            ok = document.execCommand("copy");
        } catch (e) {
            ok = false;
        }
        document.body.removeChild(textarea);
        return ok;
    }

    function copyText(text, done) {
        if (navigator.clipboard && navigator.clipboard.writeText) {
            navigator.clipboard.writeText(text).then(function () {
                done(true);
            }, function () {
                done(fallback(text));
            });
            return;
        }
        done(fallback(text));
    }

    document.addEventListener("click", function (event) {
        const target = event.target;
        if (!target || !target.closest) return;
        const button = target.closest(".copy-code");
        if (!button) return;
        event.preventDefault();
        if (event.stopImmediatePropagation) event.stopImmediatePropagation();
        else event.stopPropagation();

        const block = button.closest(".code-block");
        const code = block ? block.querySelector("pre code") : null;
        copyText(code ? code.textContent : "", function (ok) {
            setState(button, ok);
        });
    }, true);
})();
