(function () {
  "use strict";

  var pendingConfirmForm = null;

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

  function showFlash(kind, message) {
    var container = document.getElementById("app-flash-container");
    if (!container || !message) {
      return;
    }

    var alertEl = document.createElement("div");
    var baseClass =
      "mb-4 flex items-start justify-between gap-3 rounded-lg border px-4 py-3 text-sm font-medium ";

    if (kind === "error") {
      alertEl.className = baseClass + "border-red-200 bg-red-50 text-red-800";
      alertEl.setAttribute("role", "alert");
    } else if (kind === "warning") {
      alertEl.className = baseClass + "border-amber-200 bg-amber-50 text-amber-900";
      alertEl.setAttribute("role", "status");
    } else {
      alertEl.className = baseClass + "border-emerald-200 bg-emerald-50 text-emerald-900";
      alertEl.setAttribute("role", "status");
    }

    var textSpan = document.createElement("span");
    textSpan.textContent = String(message);
    alertEl.appendChild(textSpan);

    var closeBtn = document.createElement("button");
    closeBtn.type = "button";
    closeBtn.className = "min-h-[44px] min-w-[44px] shrink-0 rounded-md px-2.5 text-xs font-medium opacity-75 hover:opacity-100";
    closeBtn.setAttribute("data-alert-dismiss", "true");
    closeBtn.setAttribute("aria-label", "Dismiss notification");
    closeBtn.textContent = "Close";
    alertEl.appendChild(closeBtn);

    container.replaceChildren(alertEl);
  }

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

  // Open <dialog id="app-modal"> automatically when htmx swaps content into #app-modal-body
  document.addEventListener("htmx:afterSwap", function (event) {
    if (event.detail && event.detail.target && event.detail.target.id === "app-modal-body") {
      var modal = getModal();
      if (modal && typeof modal.showModal === "function" && !modal.open) {
        modal.showModal();
      }
    }
  });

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
        alertParent.remove();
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

    if (target.closest("[data-drawer-close]") || target.closest("[data-drawer-backdrop]")) {
      setDrawerOpen(false);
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

  // Progressive confirm dialog for forms marked with data-confirm-message
  document.addEventListener("submit", function (event) {
    var form = event.target;
    if (!(form instanceof HTMLFormElement)) {
      return;
    }

    var msg = form.getAttribute("data-confirm-message");
    if (!msg || form.getAttribute("data-confirmed") === "true") {
      form.removeAttribute("data-confirmed");
      return;
    }

    var confirmDialog = getConfirmDialog();
    var messageTarget = document.getElementById("app-confirm-message");
    if (!confirmDialog || typeof confirmDialog.showModal !== "function" || !messageTarget) {
      return;
    }

    event.preventDefault();
    pendingConfirmForm = form;
    messageTarget.textContent = msg;
    confirmDialog.showModal();
  });

  document.addEventListener("keydown", function (event) {
    if (event.key === "Escape") {
      setDrawerOpen(false);
    }
  });
})();
