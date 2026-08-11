  /** @param {HTMLElement} host @param {any[]} deliveries */
  function appendDeliveryList(host, deliveries) {
    const deliveryList = element("div", "jfs-list");
    for (const delivery of deliveries) {
      const item = element("div", "jfs-item");
      const heading = element("div", "jfs-row");
      const matchedIds = Array.isArray(property(delivery, "matchedSubscriptionIds"))
        ? property(delivery, "matchedSubscriptionIds")
        : [];
      const matchedNames = matchedIds
        .map((/** @type {any} */ id) => state.subscriptions.find(
          (/** @type {any} */ subscription) => normalizeId(property(subscription, "id")) === normalizeId(id),
        ))
        .filter(Boolean)
        .map((/** @type {any} */ subscription) => property(subscription, "targetName"));
      heading.append(element(
        "strong",
        null,
        `${matchedNames.join("、") || "已删除或变更的订阅"} → ${property(delivery, "channelName") || "通知渠道"}`,
      ));
      heading.append(element("span", "jfs-badge", deliveryStatusLabel(property(delivery, "status"))));
      item.append(heading);
      const createdAt = formatDateTime(property(delivery, "createdAt"));
      if (createdAt) {
        item.append(element("div", "jfs-muted", `创建时间：${createdAt} · 已尝试 ${property(delivery, "attemptCount") || 0} 次`));
      }

      const errorCode = property(delivery, "errorCode");
      if (errorCode) {
        item.append(element("div", "jfs-callout", deliveryErrorLabel(errorCode)));
      }

      const nextAttemptAt = formatDateTime(property(delivery, "nextAttemptAt"));
      if (nextAttemptAt && (Number(property(delivery, "status")) === 3
          || String(property(delivery, "status")).toLowerCase() === "retry")) {
        item.append(element("div", "jfs-muted", `下次自动重试：${nextAttemptAt}`));
      }

      if (booleanValue(property(delivery, "canRetry"))) {
        const actions = element("div", "jfs-actions");
        const retry = element("button", "jfs-button jfs-button-secondary", "重新投递");
        retry.type = "button";
        retry.disabled = state.busy;
        retry.addEventListener("click", () => void retryDelivery(String(property(delivery, "id"))));
        actions.append(retry);
        item.append(actions);
      }

      deliveryList.append(item);
    }

    host.append(deliveryList);
  }

  /** @returns {HTMLElement} */
  function createRecentDeliveryCard() {
    const card = element("section", "jfs-card");
    const header = element("div", "jfs-row");
    header.append(element("h3", "jfs-card-title", "最近投递"));
    if (state.deliveries.length > 0) {
      const showAll = element("button", "jfs-button jfs-button-secondary", "查看全部");
      showAll.type = "button";
      showAll.addEventListener("click", () => void openDeliveryHistory());
      header.append(showAll);
    }
    card.append(header);
    card.append(element(
      "div",
      "jfs-muted",
      "这里只显示最近 5 条；完整历史在“查看全部”中按页加载，不显示媒体标题。",
    ));
    if (state.deliveries.length === 0) {
      card.append(element("div", "jfs-muted", "还没有投递记录。新增媒体命中订阅后会显示在这里。"));
    } else {
      appendDeliveryList(card, state.deliveries);
    }
    return card;
  }

  /** @param {HTMLElement} panel */
  function renderDeliveryHistoryPage(panel) {
    const card = element("section", "jfs-card");
    const summary = element("div", "jfs-row");
    summary.append(element("h3", "jfs-card-title", `第 ${state.deliveryPage + 1} 页`));
    summary.append(element("span", "jfs-muted", `每页 ${DELIVERY_PAGE_SIZE} 条`));
    card.append(summary);
    card.append(element(
      "div",
      "jfs-muted",
      "按创建时间从新到旧显示；使用分页避免历史记录增长后拖慢页面。",
    ));

    if (state.deliveryPageLoading) {
      card.append(element("div", "jfs-muted", "正在加载投递记录…"));
    } else if (state.deliveryPageRows.length === 0) {
      card.append(element("div", "jfs-muted", state.deliveryPage === 0 ? "还没有投递记录。" : "这一页没有投递记录。"));
    } else {
      appendDeliveryList(card, state.deliveryPageRows);
    }

    const navigation = element("div", "jfs-actions");
    const previous = element("button", "jfs-button jfs-button-secondary", "上一页");
    previous.type = "button";
    previous.disabled = state.deliveryPageLoading || state.deliveryPage === 0;
    previous.addEventListener("click", () => void loadDeliveryPage(state.deliveryPage - 1));
    navigation.append(previous);
    const next = element("button", "jfs-button jfs-button-secondary", "下一页");
    next.type = "button";
    next.disabled = state.deliveryPageLoading || !state.deliveryPageHasNext;
    next.addEventListener("click", () => void loadDeliveryPage(state.deliveryPage + 1));
    navigation.append(next);
    card.append(navigation);
    panel.append(card);
  }

  /** @param {HTMLElement} root */
  function renderPanel(root) {
    const showingAllDeliveries = state.deliveryView === "all";
    const backdrop = element("div", "jfs-backdrop");
    backdrop.addEventListener("click", (/** @type {MouseEvent} */ event) => {
      if (event.target === backdrop) {
        state.open = false;
        clearChannelSetupTimer();
        render();
      }
    });
    const panel = element("section", "jfs-panel");
    panel.setAttribute("role", "dialog");
    panel.setAttribute("aria-modal", "true");
    panel.setAttribute("aria-label", showingAllDeliveries ? "全部投递" : "我的订阅");
    const header = element("header", "jfs-header");
    if (showingAllDeliveries) {
      const back = element("button", "jfs-button jfs-button-secondary", "返回");
      back.type = "button";
      back.addEventListener("click", () => {
        state.deliveryView = "main";
        render();
      });
      header.append(back);
    }
    header.append(element("h2", "jfs-title", showingAllDeliveries ? "全部投递" : "我的订阅"));
    const close = element("button", "jfs-close", "×");
    close.type = "button";
    close.setAttribute("aria-label", "关闭");
    close.addEventListener("click", () => {
      state.open = false;
      clearChannelSetupTimer();
      render();
    });
    header.append(close);
    panel.append(header);

    if (showingAllDeliveries) {
      renderDeliveryHistoryPage(panel);
      backdrop.append(panel);
      root.append(backdrop);
      return;
    }

    const contextCard = element("section", "jfs-card");
    contextCard.append(element("h3", "jfs-card-title", "当前页面"));
    if (state.context?.kind === "library") {
      const row = element("div", "jfs-row");
      const text = element("div", null);
      text.append(element("div", null, state.context.name));
      text.append(element("div", "jfs-muted", "媒体库订阅"));
      row.append(text);
      const existing = state.subscriptions.find((/** @type {any} */ item) => isLibrarySubscription(item, state.context.id));
      const toggle = element("button", `jfs-button${existing ? " jfs-button-secondary" : ""}`, existing ? "取消订阅" : "订阅媒体库");
      toggle.type = "button";
      toggle.disabled = state.busy;
      toggle.addEventListener("click", toggleCurrentLibrary);
      row.append(toggle);
      contextCard.append(row);
    } else if (state.context?.kind === "actor" || state.context?.kind === "tag") {
      const targetType = state.context.kind === "actor" ? 0 : 2;
      const existing = state.subscriptions.find(
        (/** @type {any} */ item) => isTargetSubscription(item, targetType, state.context.id, state.context.libraryId),
      );
      const row = element("div", "jfs-row");
      const text = element("div", null);
      text.append(element("div", null, state.context.name));
      text.append(element(
        "div",
        "jfs-muted",
        `${state.context.kind === "actor" ? "演员订阅" : "标签订阅"} · ${state.context.libraryName || "全部授权媒体库"}`,
      ));
      row.append(text);
      const toggle = element("button", `jfs-button${existing ? " jfs-button-secondary" : ""}`, existing ? "取消订阅" : "订阅");
      toggle.type = "button";
      toggle.disabled = state.busy;
      toggle.addEventListener(
        "click",
        () => void toggleTarget(targetType, state.context.id, state.context.name, state.context.libraryId),
      );
      row.append(toggle);
      contextCard.append(row);
    } else if (state.context?.kind === "item") {
      contextCard.append(element("div", null, state.context.name));
      if (state.context.libraryName) {
        contextCard.append(element("div", "jfs-muted", `默认范围：${state.context.libraryName}`));
      }
      if (state.context.people.length > 0) {
        contextCard.append(element("h4", "jfs-subheading", "演员"));
        const actorTargets = element("div", "jfs-targets");
        for (const actor of state.context.people) {
          const active = state.subscriptions.some(
            (/** @type {any} */ item) => isTargetSubscription(item, 0, actor.id, state.context.libraryId),
          );
          const button = element("button", "jfs-target-button", `${active ? "✓ " : "+ "}${actor.name}`);
          button.type = "button";
          button.dataset.active = String(active);
          button.disabled = state.busy;
          button.addEventListener("click", () => void toggleTarget(0, actor.id, actor.name, state.context.libraryId));
          actorTargets.append(button);
        }
        contextCard.append(actorTargets);
      }

      if (state.context.tags.length > 0) {
        contextCard.append(element("h4", "jfs-subheading", "标签"));
        const tagTargets = element("div", "jfs-targets");
        for (const tag of state.context.tags) {
          const active = state.subscriptions.some(
            (/** @type {any} */ item) => isTargetSubscription(item, 2, tag.id, state.context.libraryId),
          );
          const button = element("button", "jfs-target-button", `${active ? "✓ " : "+ "}${tag.name}`);
          button.type = "button";
          button.dataset.active = String(active);
          button.disabled = state.busy;
          button.addEventListener("click", () => void toggleTarget(2, tag.id, tag.name, state.context.libraryId));
          tagTargets.append(button);
        }
        contextCard.append(tagTargets);
      }

      if (state.context.people.length === 0 && state.context.tags.length === 0) {
        contextCard.append(element("div", "jfs-muted", "这个媒体项目没有可订阅的演员或标签。"));
      }
    } else {
      contextCard.append(element("div", "jfs-muted", "进入媒体库、演员或媒体详情页，可在这里快速订阅。"));
    }
    panel.append(contextCard);

    const channelCard = element("section", "jfs-card");
    const channelHeader = element("div", "jfs-row");
    channelHeader.append(element("h3", "jfs-card-title", `通知渠道（${state.channels.length}）`));
    const editorOpen = Boolean(state.channelEditor);
    const addChannel = element("button", "jfs-button", editorOpen ? "收起" : "添加渠道");
    addChannel.type = "button";
    addChannel.disabled = state.busy;
    addChannel.setAttribute("aria-expanded", String(editorOpen));
    addChannel.addEventListener("click", () => {
      if (state.channelEditor) {
        clearChannelSetupTimer();
        state.channelSetup = null;
        state.channelEditor = null;
        render();
        return;
      }

      openChannelEditor(null);
    });
    channelHeader.append(addChannel);
    channelCard.append(channelHeader);
    renderChannelEditor(channelCard);
    if (state.channels.length === 0) {
      channelCard.append(element("div", "jfs-muted", "尚未配置通知渠道；订阅可以保存，但暂时不会外发通知。"));
    } else {
      const channelList = element("div", "jfs-list");
      for (const channel of state.channels) {
        const channelId = String(property(channel, "id"));
        const item = element("div", "jfs-item");
        const heading = element("div", "jfs-row");
        heading.append(element("strong", null, property(channel, "name") || "未命名渠道"));
        heading.append(element("span", "jfs-muted", booleanValue(property(channel, "enabled")) ? "已启用" : "已停用"));
        item.append(heading);
        const hint = property(channel, "configHint");
        if (hint) {
          item.append(element("div", "jfs-muted", hint));
        }
        const badges = element("div", null);
        const channelProvider = String(property(channel, "provider") || "").toLowerCase();
        badges.append(element("span", "jfs-badge", providerLabel(channelProvider)));
        if (channelProvider === "ntfy") {
          badges.append(element("span", "jfs-badge jfs-badge-recommended", "推荐渠道"));
        }
        badges.append(element(
          "span",
          "jfs-badge",
          `通知名：${notificationSourceName(property(channel, "notificationSourceName"))}`,
        ));
        badges.append(element("span", "jfs-badge", privacyLabel(property(channel, "privacyLevel"))));
        if (booleanValue(property(channel, "enabled"))) {
          badges.append(element("span", "jfs-badge", healthLabel(property(channel, "healthStatus"))));
        }
        if (booleanValue(property(channel, "isDefault"))) {
          badges.append(element("span", "jfs-badge", "默认渠道"));
        }
        item.append(badges);
        const lastTestAt = formatDateTime(property(channel, "lastTestAt"));
        if (lastTestAt) {
          item.append(element("div", "jfs-muted", `最后测试：${lastTestAt}`));
        }
        const lastErrorCode = property(channel, "lastErrorCode");
        if (lastErrorCode) {
          item.append(element("div", "jfs-muted", safeProviderError({ detail: lastErrorCode })));
        }
        const actions = element("div", "jfs-actions");
        if (channelProvider === "ntfy") {
          const provisioning = element("button", "jfs-button jfs-button-secondary", "订阅信息");
          provisioning.type = "button";
          provisioning.disabled = state.busy;
          provisioning.addEventListener("click", () => void showNtfyProvisioning(channel));
          actions.append(provisioning);
        }
        const edit = element("button", "jfs-button jfs-button-secondary", "编辑");
        edit.type = "button";
        edit.disabled = state.busy;
        edit.addEventListener("click", () => openChannelEditor(channel));
        actions.append(edit);
        const test = element("button", "jfs-button jfs-button-secondary", "发送测试");
        test.type = "button";
        test.disabled = state.busy || !booleanValue(property(channel, "enabled"));
        test.addEventListener("click", () => void testChannel(channelId));
        actions.append(test);
        const deleting = state.confirmDeleteChannelId === channelId;
        const remove = element(
          "button",
          deleting ? "jfs-button jfs-button-danger" : "jfs-button jfs-button-secondary",
          deleting ? "确认删除" : "删除",
        );
        remove.type = "button";
        remove.disabled = state.busy;
        remove.addEventListener("click", () => void deleteChannel(channelId));
        actions.append(remove);
        if (deleting) {
          const keep = element("button", "jfs-button jfs-button-secondary", "保留");
          keep.type = "button";
          keep.addEventListener("click", () => {
            state.confirmDeleteChannelId = null;
            render();
          });
          actions.append(keep);
        }
        item.append(actions);
        channelList.append(item);
      }
      channelCard.append(channelList);
    }
    panel.append(channelCard);

    const subscriptionsCard = element("section", "jfs-card");
    const visibleSubscriptions = filteredSubscriptions();
    const categoryLabel = subscriptionCategoryLabel(state.subscriptionCategory);
    const categorySubscriptions = state.subscriptions.filter(
      (/** @type {any} */ subscription) => subscriptionCategoryOf(subscription) === state.subscriptionCategory,
    );
    subscriptionsCard.append(element("h3", "jfs-card-title", `订阅管理（${state.subscriptions.length}）`));
    if (state.subscriptions.length === 0) {
      subscriptionsCard.append(element("div", "jfs-muted", "还没有订阅。"));
    } else {
      const categoryActions = element("div", "jfs-actions");
      for (const [category, label] of [["actor", "演员"], ["tag", "标签"], ["library", "媒体库"]]) {
        const count = state.subscriptions.filter(
          (/** @type {any} */ subscription) => subscriptionCategoryOf(subscription) === category,
        ).length;
        const active = state.subscriptionCategory === category;
        const categoryButton = element(
          "button",
          active ? "jfs-button" : "jfs-button jfs-button-secondary",
          `${label}（${count}）`,
        );
        categoryButton.type = "button";
        categoryButton.setAttribute("aria-pressed", active ? "true" : "false");
        categoryButton.addEventListener("click", () => {
          if (state.subscriptionCategory === category) {
            return;
          }

          state.subscriptionCategory = category;
          state.subscriptionFilter = "";
          state.subscriptionEditor = null;
          render();
        });
        categoryActions.append(categoryButton);
      }
      subscriptionsCard.append(categoryActions);

      const filterForm = element("form", "jfs-form");
      const filterField = formField(
        "subscriptionFilter",
        `搜索${categoryLabel}名称或 ID`,
        state.subscriptionFilter,
        "search",
      );
      filterForm.append(filterField);
      const filterActions = element("div", "jfs-actions");
      const applyFilter = element("button", "jfs-button jfs-button-secondary", "筛选");
      applyFilter.type = "submit";
      filterActions.append(applyFilter);
      if (state.subscriptionFilter) {
        const clearFilter = element("button", "jfs-button jfs-button-secondary", "清除筛选");
        clearFilter.type = "button";
        clearFilter.addEventListener("click", () => {
          state.subscriptionFilter = "";
          render();
        });
        filterActions.append(clearFilter);
      }

      const pauseVisible = element(
        "button",
        "jfs-button jfs-button-secondary",
        state.subscriptionFilter ? "暂停筛选结果" : `暂停${categoryLabel}订阅`,
      );
      pauseVisible.type = "button";
      pauseVisible.disabled = state.busy || visibleSubscriptions.length === 0;
      pauseVisible.addEventListener("click", () => void bulkSetSubscriptionsEnabled(false));
      filterActions.append(pauseVisible);
      const enableVisible = element(
        "button",
        "jfs-button jfs-button-secondary",
        state.subscriptionFilter ? "启用筛选结果" : `启用${categoryLabel}订阅`,
      );
      enableVisible.type = "button";
      enableVisible.disabled = state.busy || visibleSubscriptions.length === 0;
      enableVisible.addEventListener("click", () => void bulkSetSubscriptionsEnabled(true));
      filterActions.append(enableVisible);
      filterForm.append(filterActions);
      filterForm.addEventListener("submit", (/** @type {SubmitEvent} */ event) => {
        event.preventDefault();
        state.subscriptionFilter = /** @type {HTMLInputElement} */ (filterField.querySelector("input")).value.trim();
        render();
      });
      subscriptionsCard.append(filterForm);

      if (visibleSubscriptions.length === 0) {
        subscriptionsCard.append(element(
          "div",
          "jfs-muted",
          categorySubscriptions.length === 0
            ? `还没有${categoryLabel}订阅。`
            : `没有符合当前筛选条件的${categoryLabel}订阅。`,
        ));
      }

      const list = element("div", "jfs-list");
      for (const subscription of visibleSubscriptions) {
        const row = element("div", "jfs-item");
        const heading = element("div", "jfs-row");
        const label = element("div", null);
        label.append(element("div", null, property(subscription, "targetName") || "未命名订阅"));
        const targetType = property(subscription, "targetType");
        const targetLabel = targetType === 0 || targetType === TARGET_ACTOR
          ? "演员"
          : targetType === 1 || targetType === TARGET_LIBRARY ? "媒体库" : "标签";
        const scopeType = property(subscription, "scopeType");
        const scopeLibrary = state.libraries.find(
          (/** @type {any} */ library) => normalizeId(library.id) === normalizeId(property(subscription, "scopeLibraryId")),
        );
        const scopeLabel = scopeType === 0 || scopeType === SCOPE_LIBRARY
          ? `指定媒体库：${scopeLibrary?.name || "当前库"}`
          : "全部授权媒体库";
        label.append(element("div", "jfs-muted", `${targetLabel} · ${scopeLabel} · ${booleanValue(property(subscription, "enabled")) ? "已启用" : "已停用"}`));
        heading.append(label);
        const status = element("span", "jfs-badge", booleanValue(property(subscription, "enabled")) ? "启用" : "暂停");
        heading.append(status);
        row.append(heading);
        const actions = element("div", "jfs-actions");
        const edit = element("button", "jfs-button jfs-button-secondary", "编辑");
        edit.type = "button";
        edit.disabled = state.busy;
        edit.addEventListener("click", () => void openSubscriptionEditor(subscription));
        actions.append(edit);
        const remove = element("button", "jfs-button jfs-button-secondary", "取消");
        remove.type = "button";
        remove.disabled = state.busy;
        remove.addEventListener("click", () => deleteSubscription(property(subscription, "id")));
        actions.append(remove);
        row.append(actions);
        if (normalizeId(state.subscriptionEditor?.id) === normalizeId(property(subscription, "id"))) {
          renderSubscriptionEditor(row);
        }
        list.append(row);
      }
      subscriptionsCard.append(list);
    }
    panel.append(subscriptionsCard);
    panel.append(createRecentDeliveryCard());
    backdrop.append(panel);
    root.append(backdrop);
  }

  function render() {
    const root = document.getElementById(ROOT_ID);
    if (!root) {
      return;
    }

    const currentPanel = /** @type {HTMLElement | null} */ (root.querySelector(".jfs-panel"));
    const panelScrollTop = currentPanel?.scrollTop ?? null;
    const toast = root.querySelector(".jfs-toast");
    root.replaceChildren();
    if (toast) {
      root.append(toast);
    }

    if (state.open) {
      renderPanel(root);
      const renderedPanel = /** @type {HTMLElement | null} */ (root.querySelector(".jfs-panel"));
      if (renderedPanel && panelScrollTop !== null) {
        renderedPanel.scrollTop = panelScrollTop;
      }
    }
  }

  async function openPanel() {
    state.deliveryView = "main";
    state.open = true;
    render();
    await refreshState();
  }
