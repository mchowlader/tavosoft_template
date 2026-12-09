(function () {
  "use strict";

  var pendingConfirmForm = null;
  var activeHtmxRequests = 0;
  var nativeSubmitting = false;
  var loaderDelayTimer = null;

  function getPageLoader() {
    return document.getElementById("app-page-loader");
  }

  function activateLoaderDom() {
    var loader = getPageLoader();
    if (!loader) {
      return;
    }
    loader.setAttribute("data-active", "true");
    if (typeof loader.showPopover === "function") {
      try {
        loader.hidePopover();
      } catch (_) {
        // Ignore if not currently open
      }
      try {
        loader.showPopover();
      } catch (_) {
        // Fallback relies on data-active="true" fixed overlay
      }
    }
  }

  function showPageLoader(immediate) {
    if (loaderDelayTimer !== null) {
      window.clearTimeout(loaderDelayTimer);
      loaderDelayTimer = null;
    }

    if (immediate) {
      activateLoaderDom();
      return;
    }

    loaderDelayTimer = window.setTimeout(function () {
      loaderDelayTimer = null;
      if (activeHtmxRequests > 0 || nativeSubmitting) {
        activateLoaderDom();
      }
    }, 60);
  }

  function hidePageLoader() {
    if (loaderDelayTimer !== null) {
      window.clearTimeout(loaderDelayTimer);
      loaderDelayTimer = null;
    }

    if (activeHtmxRequests > 0 || nativeSubmitting) {
      return;
    }

    var loader = getPageLoader();
    if (!loader) {
      return;
    }
    loader.removeAttribute("data-active");
    if (typeof loader.hidePopover === "function") {
      try {
        loader.hidePopover();
      } catch (_) {
        // Ignore if already closed
      }
    }
  }

  function setFormSubmitButtonsDisabled(form, isDisabled, deferDisable) {
    if (!form) {
      return;
    }
    var buttons = form.querySelectorAll('button[type="submit"], input[type="submit"]');
    for (var i = 0; i < buttons.length; i++) {
      var btn = buttons[i];
      if (isDisabled) {
        if (deferDisable) {
          (function (targetBtn) {
            window.setTimeout(function () {
              if (nativeSubmitting) {
                targetBtn.disabled = true;
              }
            }, 0);
          })(btn);
        } else {
          btn.disabled = true;
        }
      } else {
        btn.disabled = false;
      }
    }
  }

  function getCsrfToken() {
    var meta = document.querySelector('meta[name="csrf-token"]');
    return meta ? meta.getAttribute("content") : "";
  }

  function getModal() {
    return document.getElementById("app-modal");
  }

  function getConfirmDialog() {
    return document.getElementById("app-confirm-dialog");
  }

  function getDrawerElements() {
    return {
      drawer: document.querySelector("[data-drawer]"),
      backdrop: document.querySelector("[data-drawer-backdrop]"),
      toggleBtn: document.querySelector("[data-drawer-open]")
    };
  }

  function setDrawerOpen(isOpen) {
    var els = getDrawerElements();
    if (!els.drawer || !els.backdrop) {
      return;
    }

    var state = isOpen ? "true" : "false";
    els.drawer.setAttribute("data-open", state);
    els.drawer.setAttribute("aria-hidden", isOpen ? "false" : "true");
    els.backdrop.setAttribute("data-open", state);

    if (els.toggleBtn) {
      els.toggleBtn.setAttribute("aria-expanded", state);
    }
  }

  function dismissToast(alertEl) {
    if (!alertEl || alertEl.getAttribute("data-closing") === "true") {
      return;
    }
    alertEl.setAttribute("data-closing", "true");
    window.setTimeout(function () {
      if (alertEl.parentNode) {
        alertEl.remove();
      }
    }, 180);
  }

  function showFlash(kind, message) {
    var container = document.getElementById("app-flash-container");
    if (!container || !message) {
      return;
    }

    var normalizedKind = kind === "error" ? "error" : kind === "warning" ? "warning" : "success";
    var template = document.querySelector('template[data-toast-template="' + normalizedKind + '"]');
    if (!template || !template.content || !template.content.firstElementChild) {
      return;
    }

    var toastEl = template.content.firstElementChild.cloneNode(true);
    var messageNode = toastEl.querySelector("[data-toast-message]");
    if (messageNode) {
      messageNode.textContent = String(message);
    }

    container.replaceChildren(toastEl);
    scheduleAlertAutoDismiss(toastEl);
  }

  function scheduleAlertAutoDismiss(alertEl) {
    if (!alertEl || alertEl.getAttribute("role") !== "status") {
      return;
    }

    var timerId = null;

    function startTimer() {
      if (timerId !== null) {
        window.clearTimeout(timerId);
      }
      timerId = window.setTimeout(function () {
        dismissToast(alertEl);
      }, 3000);
    }

    function pauseTimer() {
      if (timerId !== null) {
        window.clearTimeout(timerId);
        timerId = null;
      }
    }

    alertEl.addEventListener("mouseenter", pauseTimer);
    alertEl.addEventListener("focusin", pauseTimer);
    alertEl.addEventListener("mouseleave", startTimer);
    alertEl.addEventListener("focusout", startTimer);
    startTimer();
  }

  document.querySelectorAll('#app-flash-container [role="status"]').forEach(scheduleAlertAutoDismiss);

  document.addEventListener("click", function (event) {
    document.querySelectorAll("details[data-dropdown][open]").forEach(function (dd) {
      if (!dd.contains(event.target)) {
        dd.removeAttribute("open");
      }
    });
  });

  // Attach Antiforgery token header to every non-GET htmx request
  document.addEventListener("htmx:configRequest", function (event) {
    var verb = event.detail && event.detail.verb ? event.detail.verb.toUpperCase() : "GET";
    if (verb === "GET" || verb === "HEAD" || verb === "OPTIONS") {
      return;
    }

    var token = getCsrfToken();
    if (token && event.detail && event.detail.headers) {
      event.detail.headers["X-CSRF-TOKEN"] = token;
    }
  });

  function syncPermissionMatrix(matrix) {
    if (!matrix) {
      return;
    }

    var allBoxes = matrix.querySelectorAll("[data-perm-feature]");
    var totalCount = allBoxes.length;
    var checkedCount = 0;
    var rowGroups = {};

    for (var i = 0; i < allBoxes.length; i++) {
      var box = allBoxes[i];
      var feat = box.getAttribute("data-perm-feature") || "";
      if (!rowGroups[feat]) {
        rowGroups[feat] = { total: 0, checked: 0 };
      }
      rowGroups[feat].total += 1;
      if (box.checked) {
        checkedCount += 1;
        rowGroups[feat].checked += 1;
      }
    }

    var rowAllBoxes = matrix.querySelectorAll("[data-perm-row-all]");
    for (var j = 0; j < rowAllBoxes.length; j++) {
      var rowAll = rowAllBoxes[j];
      var rowFeat = rowAll.getAttribute("data-perm-row-all") || "";
      var stats = rowGroups[rowFeat];
      if (!stats || stats.total === 0) {
        rowAll.checked = false;
        rowAll.indeterminate = false;
      } else {
        rowAll.checked = stats.checked === stats.total;
        rowAll.indeterminate = stats.checked > 0 && stats.checked < stats.total;
      }
    }

    var selectAll = matrix.querySelector("[data-perm-select-all]");
    if (selectAll) {
      selectAll.checked = totalCount > 0 && checkedCount === totalCount;
      selectAll.indeterminate = checkedCount > 0 && checkedCount < totalCount;
    }

    var countBadge = matrix.querySelector("[data-perm-count]");
    if (countBadge) {
      countBadge.textContent = checkedCount + " / " + totalCount + " selected";
    }
  }

  function syncAllPermissionMatrices(root) {
    var scope = root || document;
    var matrices = scope.querySelectorAll("[data-perm-matrix]");
    for (var i = 0; i < matrices.length; i++) {
      syncPermissionMatrix(matrices[i]);
    }
  }

  // Open <dialog id="app-modal"> automatically when htmx swaps content into #app-modal-body
  document.addEventListener("htmx:afterSwap", function (event) {
    if (event.detail && event.detail.target) {
      syncAllPermissionMatrices(event.detail.target);
      if (event.detail.target.id === "app-modal-body") {
        var modal = getModal();
        if (modal && typeof modal.showModal === "function" && !modal.open) {
          modal.showModal();
        }
      }
    }
  });

  function formatFileSize(bytes) {
    if (typeof bytes !== "number" || !isFinite(bytes) || bytes < 0) {
      return "";
    }
    if (bytes < 1024) {
      return bytes + " B";
    }
    if (bytes < 1024 * 1024) {
      return Math.round(bytes / 1024) + " KB";
    }
    return (bytes / (1024 * 1024)).toFixed(1) + " MB";
  }

  function syncFileField(field, input) {
    if (!field || !input) {
      return;
    }

    var nameEl = field.querySelector("[data-file-name]");
    var clearBtn = field.querySelector("[data-file-clear]");
    var file = input.files && input.files.length > 0 ? input.files[0] : null;

    if (file) {
      var sizeLabel = formatFileSize(file.size);
      if (nameEl) {
        nameEl.textContent = sizeLabel ? file.name + " (" + sizeLabel + ")" : file.name;
      }
      field.setAttribute("data-has-file", "true");
      if (clearBtn) {
        clearBtn.classList.remove("hidden");
      }
    } else {
      if (nameEl) {
        nameEl.textContent = nameEl.getAttribute("data-empty-text") || "No file selected";
      }
      field.setAttribute("data-has-file", "false");
      if (clearBtn) {
        clearBtn.classList.add("hidden");
      }
    }
  }

  document.addEventListener("change", function (event) {
    var target = event.target;
    if (!(target instanceof HTMLInputElement)) {
      return;
    }

    if (target.type === "file") {
      var fileField = target.closest("[data-file-field]");
      if (fileField) {
        syncFileField(fileField, target);
      }
      return;
    }

    if (target.type !== "checkbox") {
      return;
    }

    var matrix = target.closest("[data-perm-matrix]");
    if (!matrix) {
      return;
    }

    if (target.hasAttribute("data-perm-select-all")) {
      var allBoxes = matrix.querySelectorAll("[data-perm-feature]");
      for (var i = 0; i < allBoxes.length; i++) {
        if (!allBoxes[i].disabled) {
          allBoxes[i].checked = target.checked;
        }
      }
      syncPermissionMatrix(matrix);
      return;
    }

    if (target.hasAttribute("data-perm-row-all")) {
      var feat = target.getAttribute("data-perm-row-all");
      var featBoxes = matrix.querySelectorAll("[data-perm-feature]");
      for (var j = 0; j < featBoxes.length; j++) {
        if (featBoxes[j].getAttribute("data-perm-feature") === feat && !featBoxes[j].disabled) {
          featBoxes[j].checked = target.checked;
        }
      }
      syncPermissionMatrix(matrix);
      return;
    }

    if (target.hasAttribute("data-perm-feature")) {
      syncPermissionMatrix(matrix);
    }
  });

  syncAllPermissionMatrices(document);

  // Single page-middle loader for all htmx requests
  document.addEventListener("htmx:beforeRequest", function (event) {
    activeHtmxRequests += 1;

    var detail = event.detail || {};
    var verb = detail.requestConfig && detail.requestConfig.verb ? String(detail.requestConfig.verb).toLowerCase() : "get";
    showPageLoader(verb !== "get");

    if (detail.elt instanceof HTMLFormElement) {
      setFormSubmitButtonsDisabled(detail.elt, true, false);
    }
  });

  function clearHtmxLoading(event) {
    var detail = event.detail || {};
    var xhr = detail.xhr;
    var hasRedirect = xhr && typeof xhr.getResponseHeader === "function" && !!xhr.getResponseHeader("HX-Redirect");
    if (hasRedirect) {
      nativeSubmitting = true;
      showPageLoader(true);
      return;
    }

    activeHtmxRequests = Math.max(0, activeHtmxRequests - 1);
    hidePageLoader();

    if (detail.elt instanceof HTMLFormElement) {
      setFormSubmitButtonsDisabled(detail.elt, false, false);
    }
  }

  document.addEventListener("htmx:afterRequest", clearHtmxLoading);
  document.addEventListener("htmx:sendError", clearHtmxLoading);

  // Graceful feedback on 401/403/500 htmx responses
  document.addEventListener("htmx:responseError", function (event) {
    var xhr = event.detail ? event.detail.xhr : null;
    if (!xhr) {
      return;
    }

    if (xhr.status === 401) {
      window.location.href = "/login";
      return;
    }

    if (xhr.status === 403) {
      showFlash("error", "You do not have permission to perform this action.");
      return;
    }

    if (xhr.status === 429) {
      showFlash("warning", "Too many requests. Please wait a moment and try again.");
      return;
    }

    showFlash("error", "The request could not be completed. Please try again.");
  });

  // Custom HX-Trigger events from server
  document.addEventListener("closeModal", function () {
    var modal = getModal();
    if (modal && modal.open) {
      modal.close();
    }
  });

  document.addEventListener("showFlash", function (event) {
    var detail = event.detail || {};
    showFlash(detail.kind || "success", detail.message || "");
  });

  // Delegated click handlers (strictly zero inline onclick attributes)
  document.addEventListener("click", function (event) {
    var target = event.target;
    if (!(target instanceof Element)) {
      return;
    }

    var dismissBtn = target.closest("[data-alert-dismiss]");
    if (dismissBtn) {
      var alertParent = dismissBtn.closest("[role='status'], [role='alert']");
      if (alertParent) {
        dismissToast(alertParent);
      }
      return;
    }

    var modalCloseBtn = target.closest("[data-modal-close]");
    if (modalCloseBtn) {
      var modal = getModal();
      if (modal && modal.open) {
        modal.close();
      }
      return;
    }

    // Backdrop click on <dialog> closes it
    var dialog = target.tagName === "DIALOG" ? target : null;
    if (dialog && typeof dialog.getBoundingClientRect === "function") {
      var rect = dialog.getBoundingClientRect();
      var clickedOutside =
        event.clientX < rect.left ||
        event.clientX > rect.right ||
        event.clientY < rect.top ||
        event.clientY > rect.bottom;
      if (clickedOutside) {
        dialog.close();
      }
      return;
    }

    if (target.closest("[data-drawer-open]")) {
      setDrawerOpen(true);
      return;
    }

    var sidebarToggle = target.closest("[data-sidebar-toggle]");
    if (sidebarToggle) {
      var current = document.body.getAttribute("data-sidebar") === "collapsed" ? "collapsed" : "expanded";
      var next = current === "collapsed" ? "expanded" : "collapsed";
      document.body.setAttribute("data-sidebar", next);
      sidebarToggle.setAttribute("aria-expanded", next === "expanded" ? "true" : "false");
      document.cookie = "ts_sidebar=" + next + "; path=/; max-age=31536000; SameSite=Lax";
      return;
    }

    if (target.closest("[data-drawer-close]") || target.closest("[data-drawer-backdrop]")) {
      setDrawerOpen(false);
      return;
    }

    var fileClearBtn = target.closest("[data-file-clear]");
    if (fileClearBtn) {
      var fileField = fileClearBtn.closest("[data-file-field]");
      if (fileField) {
        var fileInput = fileField.querySelector('input[type="file"]');
        if (fileInput instanceof HTMLInputElement) {
          fileInput.value = "";
          syncFileField(fileField, fileInput);
          fileInput.focus();
        }
      }
      return;
    }

    var passwordToggle = target.closest("[data-password-toggle]");
    if (passwordToggle) {
      var inputId = passwordToggle.getAttribute("data-password-toggle");
      var input = inputId ? document.getElementById(inputId) : null;
      if (input && input.tagName === "INPUT") {
        var nextType = input.type === "password" ? "text" : "password";
        input.type = nextType;
        var isVisible = nextType === "text";
        passwordToggle.setAttribute("aria-pressed", isVisible ? "true" : "false");
        passwordToggle.textContent = isVisible ? "Hide" : "Show";
      }
      return;
    }

    var confirmCancelBtn = target.closest("[data-confirm-cancel]");
    if (confirmCancelBtn) {
      pendingConfirmForm = null;
      var confirmDialog = getConfirmDialog();
      if (confirmDialog && confirmDialog.open) {
        confirmDialog.close();
      }
      return;
    }

    var confirmProceedBtn = target.closest("[data-confirm-proceed]");
    if (confirmProceedBtn) {
      var dialogToClose = getConfirmDialog();
      var formToSubmit = pendingConfirmForm;
      pendingConfirmForm = null;
      if (dialogToClose && dialogToClose.open) {
        dialogToClose.close();
      }
      if (formToSubmit) {
        formToSubmit.setAttribute("data-confirmed", "true");
        if (typeof formToSubmit.requestSubmit === "function") {
          formToSubmit.requestSubmit();
        } else {
          formToSubmit.submit();
        }
      }
    }
  });

  // Progressive confirm dialog & unified native form submit loader
  document.addEventListener("submit", function (event) {
    var form = event.target;
    if (!(form instanceof HTMLFormElement)) {
      return;
    }

    var msg = form.getAttribute("data-confirm-message");
    if (msg && form.getAttribute("data-confirmed") !== "true") {
      var confirmDialog = getConfirmDialog();
      var messageTarget = document.getElementById("app-confirm-message");
      if (confirmDialog && typeof confirmDialog.showModal === "function" && messageTarget) {
        event.preventDefault();
        pendingConfirmForm = form;
        messageTarget.textContent = msg;
        confirmDialog.showModal();
        return;
      }
    }

    form.removeAttribute("data-confirmed");

    if (form.hasAttribute("hx-post") || form.hasAttribute("hx-get")) {
      return;
    }

    if (typeof form.checkValidity === "function" && !form.checkValidity()) {
      return;
    }

    if (form.getAttribute("data-submitting") === "true") {
      event.preventDefault();
      return;
    }

    form.setAttribute("data-submitting", "true");
    nativeSubmitting = true;
    showPageLoader(true);
    setFormSubmitButtonsDisabled(form, true, true);
  });

  window.addEventListener("pageshow", function () {
    activeHtmxRequests = 0;
    nativeSubmitting = false;
    hidePageLoader();
    document.querySelectorAll('form[data-submitting="true"]').forEach(function (f) {
      f.removeAttribute("data-submitting");
      setFormSubmitButtonsDisabled(f, false, false);
    });
  });

  document.addEventListener("keydown", function (event) {
    if (event.key === "Escape") {
      setDrawerOpen(false);
    }
  });
})();
