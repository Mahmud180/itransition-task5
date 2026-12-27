(function () {
  'use strict';

  document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(function (el) {
    new bootstrap.Tooltip(el, { animation: false });
  });

  var form = document.getElementById('usersForm');
  if (!form) return;

  var selectAll = document.getElementById('selectAll');
  var rows = Array.from(form.querySelectorAll('.row-check'));
  var btnBlock = document.getElementById('btnBlock');
  var btnUnblock = document.getElementById('btnUnblock');
  var btnDelete = document.getElementById('btnDelete');
  var btnDeleteUnverified = document.getElementById('btnDeleteUnverified');
  var filter = document.getElementById('userFilter');

  function visibleRows() {
    return rows.filter(function (cb) {
      return !cb.closest('tr').hidden;
    });
  }

  function selectedRows() {
    return rows.filter(function (cb) {
      return cb.checked;
    });
  }

  function refresh() {
    var picked = selectedRows();
    btnBlock.disabled = !picked.some(function (cb) { return cb.dataset.status !== 'Blocked'; });
    btnUnblock.disabled = !picked.some(function (cb) { return cb.dataset.status === 'Blocked'; });
    btnDelete.disabled = picked.length === 0;
    btnDeleteUnverified.disabled = !picked.some(function (cb) { return cb.dataset.status === 'Unverified'; });

    if (selectAll) {
      var visible = visibleRows();
      selectAll.checked = visible.length > 0 && visible.every(function (cb) { return cb.checked; });
      selectAll.indeterminate = !selectAll.checked && visible.some(function (cb) { return cb.checked; });
    }
  }

  form.addEventListener('change', function (event) {
    if (event.target === selectAll) {
      var checked = selectAll.checked;
      visibleRows().forEach(function (cb) { cb.checked = checked; });
    }
    refresh();
  });

  if (filter) {
    filter.addEventListener('input', function () {
      var q = filter.value.trim().toLowerCase();
      rows.forEach(function (cb) {
        var tr = cb.closest('tr');
        var haystack = tr.dataset.name + ' ' + tr.dataset.email;
        tr.hidden = q !== '' && haystack.indexOf(q) === -1;
        if (tr.hidden) cb.checked = false;
      });
      refresh();
    });
    filter.addEventListener('keydown', function (event) {
      if (event.key === 'Enter') event.preventDefault();
    });
  }

  refresh();
})();
