// 全站交互小工具（ui-redesign）。每个工具只认自己的 data- 属性，页面上没有对应属性就什么也不做。

// —— 延迟提交 + 撤销：代替「确认吗？」弹窗 ——
// 用法：<form data-undo="审核通过"> 。点提交后底部出现「审核通过：5 秒后生效 · 撤销」，
// 倒计时结束才真正提交；期间点「撤销」或按 Esc 就当没发生过。
// 期间离开页面，会用 keepalive 照常把这次提交发出去（用户已经决定了，不能因为翻页而丢掉）。
// 脚本失效时表单照常直接提交。
(function () {
    'use strict';

    var DELAY = 5;
    var pending = null;

    function finish(state) {
        if (!state) return;
        clearInterval(state.tick);
        clearTimeout(state.timer);
        document.removeEventListener('keydown', state.onKey);
        window.removeEventListener('pagehide', state.onLeave);
        state.buttons.forEach(function (b) { b.disabled = false; });
        pending = null;
    }

    function undo(state) {
        finish(state);
        if (state.toast.parentNode) state.toast.parentNode.removeChild(state.toast);
        if (state.submitter && state.submitter.focus) state.submitter.focus();
    }

    function commit(state) {
        finish(state);
        state.buttons.forEach(function (b) { b.disabled = true; });
        state.text.textContent = state.label + '：正在提交…';
        state.undoBtn.hidden = true;
        state.form.__undoConfirmed = true;
        HTMLFormElement.prototype.submit.call(state.form);
    }

    function start(form, submitter) {
        var label = form.getAttribute('data-undo') || '操作';

        var toast = document.createElement('div');
        toast.className = 'undo-toast';
        toast.setAttribute('role', 'status');
        toast.setAttribute('aria-live', 'polite');
        toast.style.setProperty('--undo-delay', DELAY + 's');

        var text = document.createElement('span');
        text.className = 'undo-toast-text';
        var undoBtn = document.createElement('button');
        undoBtn.type = 'button';
        undoBtn.className = 'undo-toast-btn';
        undoBtn.textContent = '撤销';
        var bar = document.createElement('span');
        bar.className = 'undo-toast-bar';
        bar.setAttribute('aria-hidden', 'true');

        toast.appendChild(text);
        toast.appendChild(undoBtn);
        toast.appendChild(bar);
        document.body.appendChild(toast);

        var left = DELAY;
        var state = {
            form: form,
            submitter: submitter,
            label: label,
            toast: toast,
            text: text,
            undoBtn: undoBtn,
            buttons: Array.prototype.slice.call(form.querySelectorAll('button[type="submit"], button:not([type])'))
        };
        var render = function () { text.textContent = label + '：' + left + ' 秒后生效'; };
        render();

        state.buttons.forEach(function (b) { b.disabled = true; });
        state.tick = setInterval(function () { left = Math.max(0, left - 1); render(); }, 1000);
        state.timer = setTimeout(function () { commit(state); }, DELAY * 1000);
        state.onKey = function (e) { if (e.key === 'Escape') undo(state); };
        state.onLeave = function () {
            try {
                fetch(form.action, { method: 'POST', body: new FormData(form), credentials: 'same-origin', keepalive: true });
            } catch (err) { }
        };
        undoBtn.addEventListener('click', function () { undo(state); });
        document.addEventListener('keydown', state.onKey);
        window.addEventListener('pagehide', state.onLeave);
        pending = state;
        undoBtn.focus({ preventScroll: true });
    }

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-undo')) return;
        if (form.__undoConfirmed) return;
        e.preventDefault();
        // 同一时间只倒计时一件事；必填项没填就交给浏览器原生提示
        if (pending) return;
        if (!form.reportValidity()) return;
        start(form, e.submitter);
    });
})();

// —— 成功提示自动收走 ——
// 布局顶部的「已保存 / 已提交 / 已通过」浮在右上角，4 秒后收走；鼠标停在上面时等移开再收。点一下立即收走。
// 失败提示（alert-danger）不在此列，一直留到用户离开页面。
(function () {
    'use strict';
    var toast = document.querySelector('main > .alert-success');
    if (!toast) return;
    var reduce = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    function remove() {
        if (!toast.parentNode) return;
        if (reduce) { toast.remove(); return; }
        toast.classList.add('is-leaving');
        toast.addEventListener('animationend', function () { toast.remove(); }, { once: true });
        setTimeout(function () { toast.remove(); }, 600);
    }

    function later(ms) {
        setTimeout(function () {
            if (toast.matches(':hover')) later(1500); else remove();
        }, ms);
    }

    toast.title = '点击关闭';
    toast.addEventListener('click', remove);
    later(4000);
})();

// —— 说明卡片（<details data-popover>）：点卡片外面或按 Esc 收起；同一时间只开一个 ——
(function () {
    'use strict';
    var all = function () { return Array.prototype.slice.call(document.querySelectorAll('details[data-popover][open]')); };
    document.addEventListener('click', function (e) {
        all().forEach(function (d) { if (!d.contains(e.target)) d.open = false; });
    });
    document.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape') return;
        all().forEach(function (d) {
            d.open = false;
            var s = d.querySelector('summary');
            if (s) s.focus();
        });
    });
    document.addEventListener('toggle', function (e) {
        var d = e.target;
        if (!(d instanceof HTMLDetailsElement) || !d.hasAttribute('data-popover') || !d.open) return;
        all().forEach(function (other) { if (other !== d) other.open = false; });
    }, true);
})();


// —— 记住上次的筛选 ——
// 页面上有 data-remember-query="键名" 的 GET 筛选表单时：带着筛选条件打开页面就记下来（不含页码）；
// 下次直接打开不带条件的网址，就自动回到上次的筛选。恢复失败（比如批次已删除被服务端改写网址）不会反复跳。
(function () {
    'use strict';
    var el = document.querySelector('[data-remember-query]');
    if (!el) return;
    var key = 'gb.q.' + el.getAttribute('data-remember-query');
    var flag = key + '.restoring';
    try {
        var params = new URLSearchParams(window.location.search);
        params.delete('page');
        var q = params.toString();
        if (q) {
            localStorage.setItem(key, q);
            sessionStorage.removeItem(flag);
            return;
        }
        var saved = localStorage.getItem(key);
        if (!saved) return;
        if (sessionStorage.getItem(flag)) {
            // 上一次恢复没成功，丢掉这份记录，按默认显示
            sessionStorage.removeItem(flag);
            localStorage.removeItem(key);
            return;
        }
        sessionStorage.setItem(flag, '1');
        window.location.replace(window.location.pathname + '?' + saved);
    } catch (e) { }
})();

// —— ⓘ 说明卡片：打开时若会超出右边，就改为向左展开 ——
(function () {
    'use strict';
    document.addEventListener('toggle', function (e) {
        var d = e.target;
        if (!(d instanceof HTMLDetailsElement) || !d.classList.contains('info-tip') || !d.open) return;
        d.classList.remove('is-flip');
        var card = d.querySelector('.info-tip-card');
        if (card && card.getBoundingClientRect().right > window.innerWidth - 12) d.classList.add('is-flip');
    }, true);
})();

// —— 决算明细表、审核详情明细表：0 值淡化（和集团汇总表一致；集团汇总表在自己的页面脚本里处理） ——
(function () {
    'use strict';
    document.querySelectorAll('.detail-table tbody td, .detail-table tfoot td').forEach(function (td) {
        if (td.textContent.trim() === '-') td.classList.add('is-zero');
    });
    // 审核详情明细表：金额为 0.00、增幅为「—」的格子同样淡化（只读展示，不改数字）
    document.querySelectorAll('.report-lines tbody td.text-end, .report-lines tfoot td.text-end').forEach(function (td) {
        var t = td.textContent.trim();
        if (t === '0.00' || t === '—' || t === '-') td.classList.add('is-zero');
    });
})();

// —— 决算明细：表格高度铺到窗口底部（留出下方分页条），页面本身不滚 ——
(function () {
    'use strict';
    if (!document.body.classList.contains('detail-body')) return;
    var scroller = document.querySelector('.detail-scroll');
    if (!scroller) return;
    var fit = function () {
        var nav = scroller.nextElementSibling;
        var navH = nav && nav.tagName === 'NAV' ? nav.getBoundingClientRect().height + 8 : 0;
        var top = scroller.getBoundingClientRect().top;
        scroller.style.height = Math.max(280, Math.floor(window.innerHeight - top - navH - 18)) + 'px';
    };
    fit();
    window.addEventListener('resize', fit);
    window.addEventListener('load', fit);
})();
