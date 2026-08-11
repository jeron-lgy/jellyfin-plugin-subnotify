  async function mountWhenReady() {
    const userId = currentUserId();
    if (state.mounted || state.mounting || !userId || !document.body) {
      return;
    }

    state.mounting = true;
    try {
      const status = await request("Subscriptions/Status");
      if (!property(status, "enabled") || !property(status, "writeApiReady") || !property(status, "webEnhancerReady")) {
        return;
      }

      if (normalizeId(currentUserId()) !== normalizeId(userId)) {
        return;
      }

      installStyles();
      const root = element("div", null);
      root.id = ROOT_ID;
      root.dataset.version = "0.2.0.1";
      document.body.append(root);
      state.mounted = true;
      state.userId = userId;
      state.context = await resolvePageContext();
      render();
      ensureUserMenuEntry();
      await refreshState();
    } catch {
      // Retry on the next session reconciliation tick.
    } finally {
      state.mounting = false;
    }
  }

  function unmountForUserChange() {
    clearChannelSetupTimer();
    document.getElementById(ROOT_ID)?.remove();
    document.getElementById("jellyfin-subscriptions-user-entry")?.remove();
    for (const menuItem of document.querySelectorAll(".jfs-action-menu-item")) {
      menuItem.remove();
    }

    state.mounted = false;
    state.mounting = false;
    state.userId = null;
    state.open = false;
    state.busy = false;
    state.subscriptions = [];
    state.deliveries = [];
    state.deliveryView = "main";
    state.deliveryPage = 0;
    state.deliveryPageRows = [];
    state.deliveryPageHasNext = false;
    state.deliveryPageLoading = false;
    state.channels = [];
    state.libraries = [];
    state.context = null;
    state.channelEditor = null;
    state.channelSetup = null;
    state.subscriptionEditor = null;
    state.nativeMenuContext = null;
    state.subscriptionCategory = "actor";
    state.subscriptionFilter = "";
  }

  async function reconcileUserSession() {
    const userId = currentUserId();
    if (state.mounted && (!userId || normalizeId(userId) !== normalizeId(state.userId))) {
      unmountForUserChange();
    }

    if (!state.mounted && userId) {
      await mountWhenReady();
    }
  }

  function handleRouteChange() {
    window.setTimeout(async () => {
      await reconcileUserSession();
      if (!state.mounted) {
        return;
      }

      state.context = await resolvePageContext();
      render();
      ensureUserMenuEntry();
    }, 100);
  }

  window.addEventListener("hashchange", handleRouteChange);
  window.addEventListener("popstate", handleRouteChange);
  document.addEventListener("click", captureNativeMenuContext, true);
  const menuObserver = new MutationObserver(() => {
    ensureUserMenuEntry();
    void ensureNativeActionMenuItem();
  });
  if (document.documentElement) {
    menuObserver.observe(document.documentElement, { childList: true, subtree: true });
  }
  window.setInterval(() => {
    void reconcileUserSession();
  }, 1000);
  void reconcileUserSession();
