(() => {
  const MAX = 10;
  const KEY = 'compare';
  const read = () => {
    try { return JSON.parse(localStorage.getItem(KEY)) || []; } catch { return []; }
  };
  const url = ids => '/compare?ids=' + ids.map(encodeURIComponent).join(',');

  const toast = document.querySelector('[data-toast]');
  let timer;
  const say = text => {
    toast.textContent = text;
    toast.hidden = false;
    clearTimeout(timer);
    timer = setTimeout(() => { toast.hidden = true; }, 3500);
  };

  const render = () => {
    const ids = read();
    const count = document.querySelector('[data-compare-count]');
    count.textContent = ids.length;
    count.hidden = ids.length === 0;
    document.querySelector('[data-compare-link]').href = ids.length ? url(ids) : '/compare';
    for (const b of document.querySelectorAll('[data-compare-id]')) {
      const on = ids.includes(b.dataset.compareId);
      b.setAttribute('aria-pressed', on);
      b.textContent = on ? 'В сравнении' : 'Сравнить';
    }
  };
  const write = ids => { localStorage.setItem(KEY, JSON.stringify(ids)); render(); };

  const page = document.querySelector('[data-compare-ids]');
  const sameList = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);
  if (page) {
    const pageIds = page.dataset.compareIds.split(',').filter(Boolean);
    const saveBtn = document.querySelector('[data-compare-save]');
    const updateSave = () => {
      if (saveBtn) saveBtn.hidden = sameList(pageIds, read());
    };
    updateSave();
    saveBtn?.addEventListener('click', () => {
      write(pageIds.slice(0, MAX));
      updateSave();
      say('Список сравнения сохранён.');
    });
    document.querySelector('[data-compare-clear]')?.addEventListener('click', () => {
      if (sameList(pageIds, read())) write([]);
    });
    page.parentElement?.addEventListener('click', e => {
      const rem = e.target.closest('[data-compare-remove]');
      if (!rem) return;
      if (sameList(pageIds, read())) {
        write(read().filter(x => x !== rem.dataset.compareRemove));
      }
    });
  } else if (document.querySelector('[data-compare-empty]')) {
    const asked = new URLSearchParams(location.search).has('ids');
    if (!asked && read().length) location.replace(url(read()));
  }
  render();
  addEventListener('storage', render);
  addEventListener('pageshow', render);

  document.addEventListener('click', e => {
    const b = e.target.closest('[data-compare-id]');
    if (!b) return;
    const ids = read();
    const id = b.dataset.compareId;
    if (ids.includes(id)) write(ids.filter(x => x !== id));
    else if (ids.length >= MAX) say(`Можно сравнить не больше ${MAX} авто. Уберите одно из сравнения.`);
    else write([...ids, id]);
  });

  document.querySelector('[data-only-diff]')?.addEventListener('change', e => {
    document.querySelector('.compare').classList.toggle('only-diff', e.target.checked);
  });

  const filter = document.querySelector('[data-filter]');
  if (filter) {
    const panel = filter.querySelector('[data-filter-panel]');
    if (panel && matchMedia('(max-width: 900px)').matches) panel.open = false;
    filter.addEventListener('change', e => {
      if (e.target.name === 'mark' && filter.elements.model) filter.elements.model.value = '';
      if (e.target.tagName === 'SELECT') filter.requestSubmit();
    });
    filter.addEventListener('formdata', e => {
      for (const [k, v] of [...e.formData]) if (v === '') e.formData.delete(k);
    });
  }

  document.querySelector('[data-upload]')?.addEventListener('submit', e => {
    const b = e.target.querySelector('button');
    b.disabled = true;
    b.textContent = 'Импортирую…';
  });
})();
