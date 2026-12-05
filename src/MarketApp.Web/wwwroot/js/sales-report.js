(() => {
  const money = new Intl.NumberFormat('ar-SD-u-nu-latn', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const longDate = new Intl.DateTimeFormat('ar-SD-u-ca-gregory-nu-latn', { dateStyle: 'long', timeZone: 'UTC' });
  const labelDate = iso => longDate.format(new Date(iso + 'T12:00:00Z'));
  function today() {
    const clock = new Intl.DateTimeFormat('en-CA', { year:'numeric',month:'2-digit',day:'2-digit',timeZone:'Africa/Khartoum' });
    const p = Object.fromEntries(clock.formatToParts(new Date()).map(x => [x.type, x.value]));
    return [p.year,p.month,p.day].join('-');
  }
  class SalesReport extends HTMLElement {
    connectedCallback() {
      this.events = new AbortController();
      this.form = this.querySelector('form');
      this.fields = this.form.elements;
      this.form.addEventListener('submit', e => { e.preventDefault(); this.refresh(); }, {signal:this.events.signal});
      this.form.addEventListener('change', e => {
        if (e.target.name === 'period') this.chooseDate(this.fields.date.value || today());
        this.refresh();
      }, {signal:this.events.signal});
      this.addEventListener('click', event => {
        const step = event.target.closest('[data-step]');
        if (step) this.move(Number(step.dataset.step));
        const day = event.target.closest('[data-day]');
        if (day) {
          this.fields.period.value = 'day';
          this.chooseDate(day.dataset.day);
          this.fields.date.focus();
          this.refresh();
        }
      }, {signal:this.events.signal});
      this.querySelector('.sr-retry').addEventListener('click', () =>
        this.fields.branch.length ? this.refresh() : this.start(), {signal:this.events.signal});
      this.start();
    }
    disconnectedCallback() { this.events?.abort(); this.request?.abort(); }
    move(offset) {
      const current = this.fields.date.value;
      const monthly = this.fields.period.value === 'month';
      if (!offset || !current) this.chooseDate(today());
      else {
        const date = new Date(current + (monthly ? '-01' : '') + 'T12:00:00Z');
        if (monthly) date.setUTCMonth(date.getUTCMonth() + offset);
        else date.setUTCDate(date.getUTCDate() + offset);
        if (date.getUTCFullYear() < 2000 || date.getUTCFullYear() > 2099) return;
        this.chooseDate(date.toISOString().slice(0,10));
      }
      this.refresh();
    }
    chooseDate(value) {
      const monthly = this.fields.period.value === 'month';
      const date = this.fields.date;
      date.type = monthly ? 'month' : 'date';
      date.min = monthly ? '2000-01' : '2000-01-01';
      date.max = monthly ? '2099-12' : '2099-12-31';
      date.value = monthly ? value.slice(0,7) : value.length === 7 ? value+'-01' : value;
      this.set('[data-step="0"]', monthly ? 'هذا الشهر' : 'اليوم');
      this.set('[data-date-label]', monthly ? 'الشهر' : 'تاريخ البيع');
    }
    set(selector, value) { this.querySelector(selector).textContent = value; }
    begin(message) {
      this.request?.abort();
      this.request = new AbortController();
      this.querySelector('.sr-results').hidden = true;
      this.set('[data-status]',message); this.set('[data-error]','');
      this.querySelector('.sr-retry').hidden = true;
      return this.request.signal;
    }
    async read(params, signal) {
      const response = await fetch('/report-data/sales?' + new URLSearchParams(params), {
        signal, cache:'no-store', headers:{ Accept:'application/json' }
      });
      if (response.redirected || response.status === 401) throw Error('انتهت الجلسة. سجّل الدخول مجددًا.');
      if (response.status === 403) throw Error('هذا التقرير غير متاح لصلاحيات حسابك في الفرع المحدد.');
      if (!response.ok) throw Error('تعذّر تحميل بيانات المبيعات. أعد المحاولة.');
      return response.json();
    }
    failed(err, signal) {
      if (signal.aborted) return;
      this.set('[data-status]','');
      this.set('[data-error]', err instanceof TypeError || err instanceof SyntaxError ?
        'تعذر الاتصال بالتقرير. تحقق من الاتصال وأعد المحاولة.' : err.message);
      this.querySelector('.sr-retry').hidden = false;
    }
    async start() {
      const signal = this.begin('جارٍ تحميل الفروع…');
      const url = new URL(location.href);
      this.fields.period.value = url.searchParams.get('period') === 'month' ? 'month' : 'day';
      this.chooseDate(url.searchParams.get('date') || today());
      if (!this.fields.date.value || !this.fields.date.validity.valid) this.chooseDate(today());
      this.fields.branch.disabled = true;
      try {
        const branches = await this.read({handler:'Branches'},signal);
        if (signal.aborted) return;
        this.fields.branch.replaceChildren(...branches.map(b => new Option(b.name,b.id)));
        if (!branches.length) { this.set('[data-status]','لا توجد فروع متاحة لهذا الحساب.'); return; }
        const branch = url.searchParams.get('branch');
        if (branches.some(b => b.id === branch)) this.fields.branch.value = branch;
        this.fields.branch.disabled = false;
        await this.refresh();
      } catch (err) { this.failed(err,signal); }
    }
    async refresh() {
      const field = this.fields.date;
      this.querySelector('[data-step="-1"]').disabled = field.value === field.min;
      this.querySelector('[data-step="1"]').disabled = field.value === field.max;
      if (!this.fields.branch.value) return;
      const signal = this.begin('جارٍ تحميل التقرير…');
      if (!this.form.checkValidity()) {
        this.set('[data-status]','اختر تاريخًا صالحًا لعرض التقرير.');
        this.fields.date.reportValidity();
        return;
      }
      const period = this.fields.period.value, date = this.fields.date.value, branch = this.fields.branch.value;
      const url = new URL(location.href);
      for (const [k,v] of Object.entries({period,date,branch})) url.searchParams.set(k,v);
      history.replaceState(history.state,'',url);
      try {
        const report = await this.read({handler:'Report',branch,period,date:period === 'month' ? date+'-01' : date},signal);
        if (!signal.aborted) this.renderReport(report,period);
      } catch (err) { this.failed(err,signal); }
    }
    renderReport(report, period) {
      this.set('#sr-scope',report.branchName);
      this.set('[data-range]',period === 'day' ? labelDate(report.from) : labelDate(report.from)+' – '+labelDate(report.through));
      this.querySelectorAll('[data-money]').forEach(el => { el.textContent = money.format(report[el.dataset.money]); });
      this.set('[data-sales-count]','عدد الفواتير · '+report.salesCount);
      this.set('[data-returns-count]','عدد المرتجعات · '+report.returnsCount);
      const table = this.querySelector('tbody');
      table.replaceChildren();
      if (period === 'month') for (const day of report.days) {
        const row = table.insertRow();
        const header = document.createElement('th');
        header.scope = 'row';
        const drill = document.createElement('button');
        drill.type = 'button';
        drill.className = 'ux-day';
        drill.dataset.day = day.day;
        drill.textContent = day.day.slice(-2);
        drill.setAttribute('aria-label', 'تقرير يوم ' + labelDate(day.day));
        header.append(drill);
        row.append(header);
        for (const [value,count] of [[day.grossSdg,day.salesCount],[day.refundsSdg,day.returnsCount],[day.netSdg,null]]) {
          const cell = row.insertCell(), n = document.createElement('bdi');
          n.dir='ltr'; n.textContent=money.format(value); cell.append(n);
          if (count !== null) { const small=document.createElement('small'); small.textContent='العدد '+count; cell.append(small); }
        }
      }
      this.querySelector('.sr-ledger').hidden = period !== 'month';
      this.querySelector('.sr-results').hidden = false;
      this.set('[data-status]', report.salesCount || report.returnsCount ? 'اكتمل تحميل التقرير.' : 'لا توجد مبيعات أو مرتجعات في هذه الفترة.');
    }
  }
  customElements.define('market-sales-report', SalesReport);
})();
