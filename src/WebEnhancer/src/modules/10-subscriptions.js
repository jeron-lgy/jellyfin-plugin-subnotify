  /** @param {any} subscription @param {string} libraryId */
  function isLibrarySubscription(subscription, libraryId) {
    const targetType = property(subscription, "targetType");
    const scopeType = property(subscription, "scopeType");
    return (targetType === TARGET_LIBRARY || targetType === 1)
      && normalizeId(property(subscription, "targetId")) === normalizeId(libraryId)
      && (scopeType === SCOPE_LIBRARY || scopeType === 0)
      && normalizeId(property(subscription, "scopeLibraryId")) === normalizeId(libraryId);
  }

  async function refreshState() {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      const status = await request("Subscriptions/Status");
      if (!property(status, "enabled") || !property(status, "writeApiReady") || !property(status, "webEnhancerReady")) {
        throw new Error("backend_not_ready");
      }

      state.providers = Array.isArray(property(status, "providers")) ? property(status, "providers") : [];

      const [subscriptions, deliveries, channels, context, libraries] = await Promise.all([
        request("Subscriptions"),
        request("Subscriptions/Deliveries?limit=5"),
        request("Subscriptions/Channels"),
        resolvePageContext(),
        loadLibraries(),
      ]);
      state.subscriptions = Array.isArray(subscriptions) ? subscriptions : [];
      state.deliveries = Array.isArray(deliveries) ? deliveries : [];
      state.channels = Array.isArray(channels) ? channels : [];
      state.context = context;
      state.libraries = libraries;
    } catch {
      showToast("订阅服务暂不可用");
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {number} page */
  async function loadDeliveryPage(page) {
    if (state.deliveryPageLoading) {
      return;
    }

    const targetPage = Math.max(0, Number(page) || 0);
    state.deliveryPageLoading = true;
    state.deliveryPage = targetPage;
    render();
    try {
      const offset = targetPage * DELIVERY_PAGE_SIZE;
      const rows = await request(
        `Subscriptions/Deliveries?limit=${DELIVERY_PAGE_SIZE + 1}&offset=${offset}`,
      );
      const values = Array.isArray(rows) ? rows : [];
      state.deliveryPageRows = values.slice(0, DELIVERY_PAGE_SIZE);
      state.deliveryPageHasNext = values.length > DELIVERY_PAGE_SIZE;
    } catch {
      state.deliveryPageRows = [];
      state.deliveryPageHasNext = false;
      showToast("无法加载全部投递记录");
    } finally {
      state.deliveryPageLoading = false;
      render();
    }
  }

  async function openDeliveryHistory() {
    state.deliveryView = "all";
    state.deliveryPageRows = [];
    state.deliveryPageHasNext = false;
    render();
    await loadDeliveryPage(0);
  }

  async function toggleCurrentLibrary() {
    const context = state.context;
    if (!context || state.busy) {
      return;
    }

    await toggleLibrary(context.id, context.name);
  }

  /** @param {string} libraryId @param {string} libraryName */
  async function toggleLibrary(libraryId, libraryName) {
    if (state.busy) {
      return;
    }

    const existing = state.subscriptions.find((/** @type {any} */ item) => isLibrarySubscription(item, libraryId));
    state.busy = true;
    render();
    try {
      if (existing) {
        await request(`Subscriptions/${encodeURIComponent(property(existing, "id"))}`, "DELETE", undefined, false);
        showToast("已取消订阅");
      } else {
        await request("Subscriptions", "POST", {
          targetType: 1,
          targetId: libraryId,
          targetName: libraryName,
          scopeType: 0,
          scopeLibraryId: libraryId,
        });
        showToast("已订阅当前媒体库");
      }
    } catch (error) {
      showToast(safeSubscriptionError(error));
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {any} subscription @param {number} targetType @param {string} targetId @param {string | null} [scopeLibraryId] */
  function isTargetSubscription(subscription, targetType, targetId, scopeLibraryId = null) {
    const value = property(subscription, "targetType");
    const targetMatches = (value === targetType
      || (targetType === 0 && value === TARGET_ACTOR)
      || (targetType === 2 && value === TARGET_TAG))
      && normalizeId(property(subscription, "targetId")) === normalizeId(targetId);
    const scopeType = property(subscription, "scopeType");
    return targetMatches && (scopeLibraryId
      ? (scopeType === 0 || scopeType === SCOPE_LIBRARY)
        && normalizeId(property(subscription, "scopeLibraryId")) === normalizeId(scopeLibraryId)
      : scopeType === 1 || scopeType === SCOPE_ALL);
  }

  /** @param {number} targetType @param {string} targetId @param {string} targetName @param {string | null} [scopeLibraryId] */
  async function toggleTarget(targetType, targetId, targetName, scopeLibraryId = null) {
    if (state.busy) {
      return;
    }

    const existing = state.subscriptions.find(
      (/** @type {any} */ subscription) => isTargetSubscription(subscription, targetType, targetId, scopeLibraryId),
    );
    state.busy = true;
    render();
    try {
      if (existing) {
        await request(`Subscriptions/${encodeURIComponent(property(existing, "id"))}`, "DELETE", undefined, false);
        showToast("已取消订阅");
      } else {
        await request("Subscriptions", "POST", {
          targetType,
          targetId,
          targetName,
          scopeType: scopeLibraryId ? 0 : 1,
          scopeLibraryId,
        });
        showToast(targetType === 0 ? "已订阅演员" : "已订阅标签");
      }
    } catch (error) {
      showToast(safeSubscriptionError(error));
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {string} subscriptionId */
  async function deleteSubscription(subscriptionId) {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/${encodeURIComponent(subscriptionId)}`, "DELETE", undefined, false);
      showToast("已取消订阅");
    } catch {
      showToast("取消失败，请稍后重试");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {string} deliveryId */
  async function retryDelivery(deliveryId) {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/Deliveries/${encodeURIComponent(deliveryId)}/Retry`, "POST", undefined, false);
      showToast("已重新加入投递队列");
    } catch {
      showToast("无法重试；请确认订阅、权限和渠道仍然有效");
    } finally {
      state.busy = false;
      await refreshState();
      if (state.deliveryView === "all") {
        await loadDeliveryPage(state.deliveryPage);
      }
    }
  }

  /** @returns {any[]} */
  function filteredSubscriptions() {
    const categorySubscriptions = state.subscriptions.filter(
      (/** @type {any} */ subscription) => subscriptionCategoryOf(subscription) === state.subscriptionCategory,
    );
    const query = state.subscriptionFilter.trim().toLowerCase();
    if (!query) {
      return categorySubscriptions;
    }

    return categorySubscriptions.filter((/** @type {any} */ subscription) => [
      property(subscription, "targetName"),
      property(subscription, "targetId"),
      property(subscription, "scopeLibraryId"),
    ].some((value) => String(value || "").toLowerCase().includes(query)));
  }

  /** @param {any} subscription */
  function subscriptionCategoryOf(subscription) {
    const value = property(subscription, "targetType");
    const text = String(value ?? "").toLowerCase();
    if (value === 0 || text === "actor") {
      return "actor";
    }

    if (value === 1 || text === "library") {
      return "library";
    }

    return "tag";
  }

  /** @param {string} category */
  function subscriptionCategoryLabel(category) {
    if (category === "actor") {
      return "演员";
    }

    if (category === "library") {
      return "媒体库";
    }

    return "标签";
  }

  /** @param {boolean} enabled */
  async function bulkSetSubscriptionsEnabled(enabled) {
    const subscriptions = filteredSubscriptions().filter(
      (/** @type {any} */ subscription) => booleanValue(property(subscription, "enabled")) !== enabled,
    );
    if (state.busy || subscriptions.length === 0) {
      return;
    }

    state.busy = true;
    render();
    try {
      for (const subscription of subscriptions) {
        const scope = property(subscription, "scopeType");
        await request(`Subscriptions/${encodeURIComponent(property(subscription, "id"))}`, "PUT", {
          scopeType: scope === SCOPE_LIBRARY ? 0 : scope === SCOPE_ALL ? 1 : Number(scope),
          scopeLibraryId: property(subscription, "scopeLibraryId") || null,
          enabled,
        });
      }

      showToast(enabled ? `已启用 ${subscriptions.length} 个订阅` : `已暂停 ${subscriptions.length} 个订阅`);
    } catch {
      showToast("批量操作未全部完成，请刷新后检查");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {any} subscription */
  async function openSubscriptionEditor(subscription) {
    if (state.busy) {
      return;
    }

    const subscriptionId = String(property(subscription, "id") || "");
    state.busy = true;
    render();
    try {
      const channelIds = await request(`Subscriptions/${encodeURIComponent(subscriptionId)}/Channels`);
      state.subscriptionEditor = {
        id: subscriptionId,
        targetName: property(subscription, "targetName") || "订阅",
        scopeType: property(subscription, "scopeType") === 0 || property(subscription, "scopeType") === SCOPE_LIBRARY ? 0 : 1,
        scopeLibraryId: property(subscription, "scopeLibraryId") || "",
        enabled: booleanValue(property(subscription, "enabled")),
        useDefaultChannels: !Array.isArray(channelIds) || channelIds.length === 0,
        channelIds: Array.isArray(channelIds) ? channelIds.map(String) : [],
      };
    } catch {
      showToast("无法读取订阅设置");
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {HTMLFormElement} form */
  async function saveSubscription(form) {
    const editor = state.subscriptionEditor;
    if (!editor || state.busy) {
      return;
    }

    const scopeType = Number(/** @type {HTMLSelectElement} */ (form.querySelector('[name="subscriptionScope"]'))?.value);
    const scopeLibraryId = /** @type {HTMLSelectElement} */ (form.querySelector('[name="subscriptionLibrary"]'))?.value || null;
    const enabled = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="subscriptionEnabled"]'))?.checked);
    const useDefaults = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="subscriptionUseDefaults"]'))?.checked);
    const channelIds = useDefaults
      ? []
      : [...form.querySelectorAll('[name="subscriptionChannel"]:checked')]
          .map((input) => /** @type {HTMLInputElement} */ (input).value);
    if (scopeType === 0 && !scopeLibraryId) {
      showToast("请选择媒体库");
      return;
    }

    if (!useDefaults && channelIds.length === 0) {
      showToast("请选择至少一个通知渠道，或使用默认渠道");
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/${encodeURIComponent(editor.id)}`, "PUT", {
        scopeType,
        scopeLibraryId: scopeType === 0 ? scopeLibraryId : null,
        enabled,
        channelIds,
      });
      state.subscriptionEditor = null;
      showToast("订阅设置已保存");
    } catch (error) {
      showToast(safeSubscriptionError(error));
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {any | null} channel */
