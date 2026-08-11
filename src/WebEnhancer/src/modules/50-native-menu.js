  function ensureUserMenuEntry() {
    if (!state.mounted || document.getElementById("jellyfin-subscriptions-user-entry")) {
      return;
    }

    const userButton = document.querySelector(
      ".headerUserButton, button[data-action='user'], button[aria-label*='用户'], button[aria-label*='User'], button[title*='用户'], button[title*='User']",
    );
    if (!userButton?.parentElement) {
      return;
    }

    const entry = element("button", "jfs-menu-entry", "🔔");
    entry.id = "jellyfin-subscriptions-user-entry";
    entry.type = "button";
    entry.title = "我的订阅";
    entry.setAttribute("aria-label", "我的订阅");
    entry.addEventListener("click", () => void openPanel());
    userButton.parentElement.insertBefore(entry, userButton);
  }

  /** @param {MouseEvent} event */
  function captureNativeMenuContext(event) {
    const target = event.target instanceof Element ? event.target : null;
    const trigger = target?.closest("button.btnMoreCommands, button[data-action='menu']");
    if (!trigger) {
      return;
    }

    const card = trigger.closest("[data-id][data-type]");
    if (card) {
      state.nativeMenuContext = {
        itemId: card.getAttribute("data-id"),
        itemType: card.getAttribute("data-type"),
      };
    } else {
      state.nativeMenuContext = {
        itemId: getParameterIgnoreCase(getHashParameters(), "id"),
        itemType: null,
      };
    }

    window.setTimeout(() => void ensureNativeActionMenuItem(), 0);
  }

  /** @returns {Promise<any | null>} */
  async function resolveNativeMenuTarget() {
    const context = state.nativeMenuContext;
    if (!context?.itemId) {
      return null;
    }

    const item = await getItem(context.itemId);
    const itemType = property(item, "type") || context.itemType;
    if (itemType === "Person") {
      const currentContext = state.context?.kind === "actor"
        && normalizeId(state.context.id) === normalizeId(property(item, "id"))
        ? state.context
        : null;
      return {
        kind: "actor",
        id: property(item, "id"),
        name: property(item, "name") || "演员",
        scopeLibraryId: currentContext?.libraryId || null,
      };
    }

    if (itemType === "CollectionFolder") {
      return {
        kind: "library",
        id: property(item, "id"),
        name: property(item, "name") || "媒体库",
      };
    }

    return null;
  }

  /** @param {any} target */
  function findNativeMenuSubscription(target) {
    return target.kind === "actor"
      ? state.subscriptions.find(
          (/** @type {any} */ subscription) => isTargetSubscription(
            subscription,
            0,
            target.id,
            target.scopeLibraryId,
          ),
        )
      : state.subscriptions.find(
          (/** @type {any} */ subscription) => isLibrarySubscription(subscription, target.id),
        );
  }

  /** @param {any} target @param {HTMLButtonElement} button */
  async function toggleNativeMenuSubscription(target, button) {
    if (state.busy) {
      return;
    }

    button.disabled = true;
    const label = button.querySelector(".actionSheetItemText");
    if (label) {
      label.textContent = "处理中…";
    }

    if (target.kind === "actor") {
      await toggleTarget(0, target.id, target.name, target.scopeLibraryId);
    } else {
      await toggleLibrary(target.id, target.name);
    }
  }

  async function ensureNativeActionMenuItem() {
    const scrollers = [...document.querySelectorAll(".dialog.actionSheet.opened .actionSheetScroller")];
    for (const scroller of scrollers) {
      if (scroller.querySelector(".jfs-action-menu-item")
          || scroller.getAttribute("data-jfs-subscription-pending") === "true") {
        continue;
      }

      scroller.setAttribute("data-jfs-subscription-pending", "true");
      try {
        const [target, subscriptions] = await Promise.all([
          resolveNativeMenuTarget(),
          request("Subscriptions"),
        ]);
        if (!target || !document.contains(scroller)) {
          continue;
        }

        state.subscriptions = Array.isArray(subscriptions) ? subscriptions : [];
        const existing = findNativeMenuSubscription(target);
        const button = element("button", "listItem listItem-button actionSheetMenuItem emby-button jfs-action-menu-item");
        button.type = "button";
        button.dataset.id = "jfs-toggle-subscription";
        const icon = element(
          "span",
          `actionsheetMenuItemIcon listItemIcon listItemIcon-transparent material-icons ${existing ? "notifications_off" : "notifications"}`,
        );
        icon.setAttribute("aria-hidden", "true");
        const body = element("div", "listItemBody actionsheetListItemBody");
        body.append(element(
          "div",
          "listItemBodyText actionSheetItemText",
          existing
            ? `取消订阅${target.kind === "actor" ? "演员" : "媒体库"}`
            : `订阅${target.kind === "actor" ? "演员" : "媒体库"}`,
        ));
        button.append(icon, body);
        button.addEventListener("click", () => void toggleNativeMenuSubscription(target, button));

        const playlist = scroller.querySelector('[data-id="addtoplaylist"]');
        const insertionPoint = playlist?.nextElementSibling;
        scroller.insertBefore(button, insertionPoint || null);
      } catch {
        // Unsupported or inaccessible action-sheet contexts remain unchanged.
      } finally {
        scroller.removeAttribute("data-jfs-subscription-pending");
      }
    }
  }
