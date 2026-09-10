// 画面のちょっとした補助だけを担当する。表示や計算はすべてサーバー側で行っている。
(function () {
    "use strict";

    // 数量セレクトを変えたら、その場でフォームを送信して小計を更新する。
    document.querySelectorAll("[data-autosubmit]").forEach(function (el) {
        el.addEventListener("change", function () {
            var form = el.closest("form");
            if (form) { form.submit(); }
        });
    });

    // 削除やキャンセルなど、戻せない操作の前に確認する。
    document.querySelectorAll("[data-confirm]").forEach(function (el) {
        el.addEventListener("click", function (e) {
            if (!window.confirm(el.getAttribute("data-confirm"))) {
                e.preventDefault();
            }
        });
    });

    // 郵便番号を入れたら都道府県以降の入力欄へ移動しやすいよう、数字だけに整形する。
    document.querySelectorAll("[data-postal]").forEach(function (el) {
        el.addEventListener("blur", function () {
            el.value = el.value.replace(/[^0-9]/g, "").slice(0, 7);
        });
    });

    // 検索条件を変えたら自動で絞り込む（並び替えなど）。
    document.querySelectorAll("[data-filter-submit]").forEach(function (el) {
        el.addEventListener("change", function () {
            var form = el.closest("form");
            if (form) { form.submit(); }
        });
    });
})();
