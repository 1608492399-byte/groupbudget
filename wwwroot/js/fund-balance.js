/* 资金报表 · 最新余额：资金分布 / 可用性 / 银行筛选，单位展开，元↔万元切换 */
(() => {
  const card = document.getElementById('fundBalance');
  if (!card) return;

  const tbody = card.querySelector('.fb-table tbody');
  const distSel = document.getElementById('fbDist');
  const kindSel = document.getElementById('fbKind');
  const bankSel = document.getElementById('fbBank');
  const hint = document.getElementById('fbHint');

  // 按源表格顺序把「单位行 + 其后的账户行」归成组
  const groups = [];
  let current = null;
  Array.from(tbody.children).forEach(tr => {
    if (tr.classList.contains('fb-unit-row')) {
      current = { unit: tr, accounts: [] };
      groups.push(current);
    } else if (tr.classList.contains('fb-acc-row') && current) {
      current.accounts.push(tr);
    }
  });

  let scale = 1;
  const fmt = raw => {
    const n = (Number(raw) || 0) / scale;
    return n.toLocaleString('zh-CN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  };
  const paint = () => {
    card.querySelectorAll('.fb-amt').forEach(el => {
      if (el.dataset.v === undefined) return;
      el.textContent = fmt(el.dataset.v);
    });
  };
  const setAmounts = (tr, closing, available, unavailable) => {
    const put = (role, value) => {
      const cell = tr.querySelector(`.fb-amt[data-role="${role}"]`);
      if (!cell) return;
      cell.dataset.v = value.toFixed(2);
      cell.textContent = fmt(value);
    };
    put('closing', closing);
    put('available', available);
    put('unavailable', unavailable);
  };

  card.querySelectorAll('.fb-unit').forEach(btn => {
    btn.addEventListener('click', () => {
      card.querySelectorAll('.fb-unit').forEach(b => b.classList.toggle('is-active', b === btn));
      scale = Number(btn.dataset.scale) || 1;
      paint();
    });
  });

  const applyFilters = () => {
    const dist = distSel ? distSel.value : '';
    const kind = kindSel ? kindSel.value : '';
    const bank = bankSel ? bankSel.value : '';
    const filtering = !!(dist || kind || bank);

    let shownAccounts = 0;
    let totalAccounts = 0;
    let tClosing = 0, tAvailable = 0, tUnavailable = 0;

    groups.forEach(({ unit, accounts }) => {
      const expanded = unit.querySelector('.fb-toggle-row').getAttribute('aria-expanded') === 'true';
      let c = 0, a = 0, u = 0, kept = 0;

      accounts.forEach(tr => {
        totalAccounts++;
        const match = (!dist || tr.dataset.dist === dist)
          && (!bank || tr.dataset.bank === bank)
          && (!kind || tr.dataset.kind === kind);
        tr.hidden = !(match && expanded);
        if (!match) return;
        kept++;
        c += Number(tr.dataset.closing) || 0;
        a += Number(tr.dataset.available) || 0;
        u += Number(tr.dataset.unavailable) || 0;
      });

      unit.hidden = filtering && kept === 0;
      if (kept > 0) {
        shownAccounts += kept;
        tClosing += c;
        tAvailable += a;
        tUnavailable += u;
        setAmounts(unit, c, a, u);
      }
    });

    setAmounts(tbody.querySelector('.fb-total-row'), tClosing, tAvailable, tUnavailable);
    if (hint) {
      hint.textContent = filtering
        ? `已筛出 ${shownAccounts} / ${totalAccounts} 个账户`
        : `共 ${totalAccounts} 个账户`;
    }
  };

  groups.forEach(({ unit, accounts }) => {
    const btn = unit.querySelector('.fb-toggle-row');
    unit.addEventListener('click', event => {
      if (event.target === btn || btn.contains(event.target) || event.target.closest('.fb-amt') === null) {
        const next = btn.getAttribute('aria-expanded') !== 'true';
        btn.setAttribute('aria-expanded', next ? 'true' : 'false');
        btn.textContent = next ? '▾' : '▸';
        applyFilters();
      }
    });
  });

  [distSel, kindSel, bankSel].forEach(sel => sel && sel.addEventListener('change', applyFilters));
  applyFilters();
})();
