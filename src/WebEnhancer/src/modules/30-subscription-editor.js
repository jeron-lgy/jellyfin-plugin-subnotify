  /** @param {HTMLElement} card */
  function renderSubscriptionEditor(card) {
    const editor = state.subscriptionEditor;
    if (!editor) {
      return;
    }

    const wrapper = element("div", "jfs-inline-editor");
    const heading = element("h4", "jfs-subheading jfs-subscription-editor-heading", `编辑：${editor.targetName}`);
    heading.tabIndex = -1;
    wrapper.append(heading);
    const form = element("form", "jfs-form");

    const scopeWrapper = element("label", "jfs-field");
    scopeWrapper.append(element("span", "jfs-field-label", "作用范围"));
    const scope = element("select", "jfs-select");
    scope.name = "subscriptionScope";
    for (const [value, label] of [["1", "所有有权访问的媒体库"], ["0", "指定媒体库"]]) {
      const option = element("option", null, label);
      option.value = value;
      option.selected = Number(value) === editor.scopeType;
      scope.append(option);
    }
    scopeWrapper.append(scope);
    form.append(scopeWrapper);

    const libraryWrapper = element("label", "jfs-field");
    libraryWrapper.append(element("span", "jfs-field-label", "媒体库"));
    const library = element("select", "jfs-select");
    library.name = "subscriptionLibrary";
    const placeholder = element("option", null, "请选择媒体库");
    placeholder.value = "";
    library.append(placeholder);
    for (const item of state.libraries) {
      const option = element("option", null, item.name);
      option.value = item.id;
      option.selected = normalizeId(item.id) === normalizeId(editor.scopeLibraryId);
      library.append(option);
    }
    libraryWrapper.append(library);
    form.append(libraryWrapper);
    form.append(element(
      "div",
      "jfs-callout",
      "演员或标签使用“指定媒体库”时，目标必须确实存在于该媒体库；服务端会在保存时重新验证，避免订阅到无效范围。",
    ));
    const syncScope = () => {
      library.disabled = scope.value !== "0";
    };
    scope.addEventListener("change", syncScope);
    syncScope();

    form.append(checkboxField("subscriptionEnabled", "启用此订阅", editor.enabled));
    const defaults = checkboxField("subscriptionUseDefaults", "使用我的默认通知渠道", editor.useDefaultChannels);
    form.append(defaults);
    if (state.channels.length > 0) {
      const channelGroup = element("div", "jfs-field");
      channelGroup.append(element("span", "jfs-field-label", "渠道覆盖"));
      for (const channel of state.channels) {
        const checkbox = checkboxField(
          "subscriptionChannel",
          property(channel, "name") || "通知渠道",
          editor.channelIds.some((/** @type {string} */ id) => normalizeId(id) === normalizeId(property(channel, "id"))),
        );
        /** @type {HTMLInputElement} */ (checkbox.querySelector("input")).value = property(channel, "id");
        channelGroup.append(checkbox);
      }
      form.append(channelGroup);
      const syncChannels = () => {
        const disabled = /** @type {HTMLInputElement} */ (defaults.querySelector("input")).checked;
        for (const checkbox of channelGroup.querySelectorAll("input")) {
          checkbox.disabled = disabled;
        }
      };
      defaults.querySelector("input").addEventListener("change", syncChannels);
      syncChannels();
    }

    const actions = element("div", "jfs-actions");
    const save = element("button", "jfs-button", "保存订阅");
    save.type = "submit";
    save.disabled = state.busy;
    actions.append(save);
    const cancel = element("button", "jfs-button jfs-button-secondary", "取消编辑");
    cancel.type = "button";
    cancel.addEventListener("click", () => {
      state.subscriptionEditor = null;
      render();
    });
    actions.append(cancel);
    form.append(actions);
    form.addEventListener("submit", (/** @type {SubmitEvent} */ event) => {
      event.preventDefault();
      void saveSubscription(form);
    });
    wrapper.append(form);
    card.append(wrapper);
  }

  /** @param {HTMLElement} root */
