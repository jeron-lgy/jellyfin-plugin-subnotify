  /** @param {unknown} value */
  function safeHttpsUrl(value) {
    try {
      const url = new URL(String(value || ""));
      return url.protocol === "https:" && !url.username && !url.password ? url.href : "";
    } catch {
      return "";
    }
  }

  /**
   * @param {string} label
   * @param {string} downloadUrl
   * @param {string} description
   * @param {string} buttonLabel
   */
  function createNtfyDownloadCard(label, downloadUrl, description, buttonLabel) {
    const card = element("section", "jfs-download-card");
    card.append(element("h6", "jfs-subheading", label));
    card.append(createLocalQrImage(downloadUrl, `${label}二维码`));
    card.append(element("div", "jfs-muted jfs-qr-status", description));
    const actions = element("div", "jfs-actions");
    const download = element("a", "jfs-button jfs-button-secondary", buttonLabel);
    download.href = downloadUrl;
    download.target = "_blank";
    download.rel = "noopener noreferrer";
    actions.append(download);
    card.append(actions);
    return card;
  }

  /** @param {any | null} channel */
  function openChannelEditor(channel) {
    clearChannelSetupTimer();
    state.channelSetup = null;
    const providers = availableProviders();
    const defaultProvider = providers.find(
      (/** @type {any} */ provider) => providerSetupKind(property(provider, "key")) === "topic_provisioning",
    ) || providers.find(
      (/** @type {any} */ provider) => providerSetupKind(property(provider, "key")) === "qr_pairing",
    ) || providers[0];
    const defaultProviderKey = property(defaultProvider, "key") || "generic_webhook";
    state.channelEditor = channel
      ? {
          id: property(channel, "id"),
          provider: property(channel, "provider") || "generic_webhook",
          name: property(channel, "name") || "",
          notificationSourceName: property(channel, "notificationSourceName") || "Jellyfin",
          privacyLevel: privacyValue(property(channel, "privacyLevel")),
          enabled: booleanValue(property(channel, "enabled")),
          isDefault: booleanValue(property(channel, "isDefault")),
          configHint: property(channel, "configHint") || "",
        }
      : {
          id: null,
          provider: defaultProviderKey,
          name: providerLabel(defaultProviderKey),
          notificationSourceName: "Jellyfin",
          privacyLevel: 1,
          enabled: true,
          isDefault: state.channels.length === 0,
          configHint: "",
        };
    state.confirmDeleteChannelId = null;
    render();
    window.requestAnimationFrame(() => {
      const root = document.getElementById(ROOT_ID);
      const heading = /** @type {HTMLElement | null} */ (root?.querySelector(".jfs-channel-editor-heading"));
      if (!heading) {
        return;
      }

      heading.scrollIntoView({
        behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth",
        block: "start",
      });
      const nameInput = /** @type {HTMLInputElement | null} */ (root?.querySelector('input[name="channelName"]'));
      (nameInput || heading).focus({ preventScroll: true });
      nameInput?.select();
    });
  }

  function clearChannelSetupTimer() {
    if (state.channelSetupTimer !== null) {
      window.clearTimeout(state.channelSetupTimer);
      state.channelSetupTimer = null;
    }
  }

  /** @param {number} seconds */
  function scheduleChannelSetupPoll(seconds) {
    clearChannelSetupTimer();
    if (!state.open || !state.channelSetup || state.channelSetup.status !== "pending") {
      return;
    }

    state.channelSetupTimer = window.setTimeout(
      () => {
        state.channelSetupTimer = null;
        void pollChannelSetup();
      },
      Math.max(10, Number(seconds) || 10) * 1000,
    );
  }

  async function pollChannelSetup() {
    const setup = state.channelSetup;
    if (!setup || setup.status !== "pending" || !state.open) {
      return;
    }

    try {
      const result = await request(
        `Subscriptions/Providers/${encodeURIComponent(setup.provider)}/SetupSessions/${encodeURIComponent(setup.id)}`,
      );
      if (state.channelSetup?.id !== setup.id) {
        return;
      }

      const status = String(property(result, "status") || "pending").toLowerCase();
      if (status === "completed") {
        clearChannelSetupTimer();
        let applicationMessage = "";
        const completedChannelId = String(property(result, "channelId") || "");
        if (setup.applyToAllSubscriptions && completedChannelId) {
          try {
            const updated = await applyChannelToAllSubscriptions(completedChannelId);
            applicationMessage = `；${channelApplicationMessage(updated)}`;
          } catch {
            applicationMessage = "；渠道已保存，但批量应用失败";
          }
        }
        state.channelSetup = null;
        state.channelEditor = null;
        const testErrorCode = property(result, "testErrorCode");
        showToast(testErrorCode
          ? `扫码绑定成功；${safeProviderError({ detail: testErrorCode })}${applicationMessage}`
          : `扫码绑定成功，测试通知已发送${applicationMessage}`);
        await refreshState();
        return;
      }

      if (status === "expired") {
        clearChannelSetupTimer();
        setup.status = "expired";
        render();
        return;
      }

      setup.pollAfterSeconds = Math.max(10, Number(property(result, "pollAfterSeconds")) || 10);
      render();
      scheduleChannelSetupPoll(setup.pollAfterSeconds);
    } catch (error) {
      if (state.channelSetup?.id !== setup.id) {
        return;
      }

      setup.status = "error";
      setup.error = safeProviderError(error);
      render();
    }
  }

  /** @param {boolean} notifyServer */
  async function cancelChannelSetup(notifyServer) {
    const setup = state.channelSetup;
    clearChannelSetupTimer();
    state.channelSetup = null;
    if (notifyServer && setup?.status === "pending") {
      try {
        await request(
          `Subscriptions/Providers/${encodeURIComponent(setup.provider)}/SetupSessions/${encodeURIComponent(setup.id)}`,
          "DELETE",
          undefined,
          false,
        );
      } catch {
        // The server may already have expired or completed the session.
      }
    }
  }

  /** @param {string} text @param {string} successMessage */
  async function copyProvisioningText(text, successMessage) {
    try {
      await navigator.clipboard.writeText(text);
      showToast(successMessage);
    } catch {
      showToast("复制失败，请长按文本手动复制");
    }
  }

  /**
   * @param {string} name
   * @param {string} notificationSourceName
   * @param {number} privacyLevel
   * @param {boolean} isDefault
   * @param {boolean} applyToAllSubscriptions
   */
  async function beginNtfyProvisioning(
    name,
    notificationSourceName,
    privacyLevel,
    isDefault,
    applyToAllSubscriptions,
  ) {
    state.busy = true;
    render();
    let created = false;
    try {
      const result = await request(
        "Subscriptions/Providers/Ntfy/Channels",
        "POST",
        { name, notificationSourceName, privacyLevel, isDefault },
      );
      const channelId = String(property(result, "channelId") || "");
      let applicationMessage = "";
      if (applyToAllSubscriptions && channelId) {
        try {
          const updated = await applyChannelToAllSubscriptions(channelId);
          applicationMessage = channelApplicationMessage(updated);
        } catch {
          applicationMessage = "ntfy 渠道已创建，但批量应用失败";
        }
      }
      state.channelSetup = {
        status: "provisioned",
        provider: "ntfy",
        channelId,
        serverUrl: String(property(result, "serverUrl") || ""),
        topic: String(property(result, "topic") || ""),
        androidDeepLink: String(property(result, "androidDeepLink") || ""),
        webTopicUrl: String(property(result, "webTopicUrl") || ""),
        androidDownloadUrl: safeHttpsUrl(property(result, "androidDownloadUrl")),
        iosDownloadUrl: safeHttpsUrl(property(result, "iosDownloadUrl")),
        requiresReprovisioning: booleanValue(property(result, "requiresReprovisioning")),
      };
      created = true;
      if (applicationMessage) {
        showToast(applicationMessage);
      }
    } catch (error) {
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      if (created) {
        await refreshState();
      } else {
        render();
      }
    }
  }

  /** @param {any} channel */
  async function showNtfyProvisioning(channel) {
    if (state.busy) {
      return;
    }

    openChannelEditor(channel);
    state.busy = true;
    render();
    try {
      const channelId = String(property(channel, "id") || "");
      const result = await request(
        `Subscriptions/Providers/Ntfy/Channels/${encodeURIComponent(channelId)}/Provisioning`,
      );
      state.channelSetup = {
        status: "provisioned",
        provider: "ntfy",
        channelId,
        serverUrl: String(property(result, "serverUrl") || ""),
        topic: String(property(result, "topic") || ""),
        androidDeepLink: String(property(result, "androidDeepLink") || ""),
        webTopicUrl: String(property(result, "webTopicUrl") || ""),
        androidDownloadUrl: safeHttpsUrl(property(result, "androidDownloadUrl")),
        iosDownloadUrl: safeHttpsUrl(property(result, "iosDownloadUrl")),
        requiresReprovisioning: booleanValue(property(result, "requiresReprovisioning")),
      };
    } catch (error) {
      state.channelEditor = null;
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      render();
    }
  }

  /**
   * @param {string} provider
   * @param {string} name
   * @param {string} notificationSourceName
   * @param {number} privacyLevel
   * @param {boolean} isDefault
   * @param {boolean} applyToAllSubscriptions
   */
  async function beginChannelSetup(
    provider,
    name,
    notificationSourceName,
    privacyLevel,
    isDefault,
    applyToAllSubscriptions,
  ) {
    state.busy = true;
    render();
    try {
      const session = await request(
        `Subscriptions/Providers/${encodeURIComponent(provider)}/SetupSessions`,
        "POST",
        { name, notificationSourceName, privacyLevel, isDefault },
      );
      state.channelSetup = {
        id: String(property(session, "id") || ""),
        provider,
        qrCodeUrl: String(property(session, "qrCodeUrl") || ""),
        expiresAt: property(session, "expiresAt"),
        pollAfterSeconds: Math.max(10, Number(property(session, "pollAfterSeconds")) || 10),
        applyToAllSubscriptions,
        status: "pending",
        error: null,
      };
      render();
      scheduleChannelSetupPoll(state.channelSetup.pollAfterSeconds);
    } catch (error) {
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {string} channelId */
  async function applyChannelToAllSubscriptions(channelId) {
    const result = await request(
      `Subscriptions/Channels/${encodeURIComponent(channelId)}/ApplyToAllSubscriptions`,
      "POST",
    );
    return Math.max(0, Number(property(result, "updatedSubscriptions")) || 0);
  }

  /** @param {number} updatedSubscriptions */
  function channelApplicationMessage(updatedSubscriptions) {
    if (state.subscriptions.length === 0) {
      return "当前没有可应用的现有订阅";
    }

    return updatedSubscriptions === 0
      ? "所有现有订阅已包含此渠道"
      : `已新增到 ${updatedSubscriptions} 个现有订阅`;
  }

  /** @param {HTMLFormElement} form */
  async function saveChannel(form) {
    if (state.busy || !state.channelEditor) {
      return;
    }

    const name = /** @type {HTMLInputElement} */ (form.querySelector('[name="channelName"]'))?.value.trim();
    const notificationSourceNameValue = /** @type {HTMLInputElement} */ (
      form.querySelector('[name="channelNotificationSourceName"]')
    )?.value;
    const notificationSourceNameNormalized = notificationSourceName(notificationSourceNameValue);
    const provider = state.channelEditor.id
      ? state.channelEditor.provider
      : /** @type {HTMLSelectElement} */ (form.querySelector('[name="channelProvider"]'))?.value;
    const privacyLevel = Number(/** @type {HTMLSelectElement} */ (form.querySelector('[name="channelPrivacy"]'))?.value);
    const isDefault = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="channelDefault"]'))?.checked);
    const applyToAllSubscriptions = Boolean(/** @type {HTMLInputElement} */ (
      form.querySelector('[name="channelApplyToAllSubscriptions"]')
    )?.checked);
    const enabled = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="channelEnabled"]'))?.checked);
    const editor = state.channelEditor;
    if (!name || !provider) {
      showToast("请填写渠道名称并选择渠道类型");
      return;
    }
    if (!String(notificationSourceNameValue || "").trim() || notificationSourceNameNormalized.length > 32) {
      showToast("通知名称需填写 1–32 个字符");
      return;
    }

    const setupKind = providerSetupKind(provider);
    if (!editor.id && setupKind === "qr_pairing") {
      await beginChannelSetup(
        provider,
        name,
        notificationSourceNameNormalized,
        privacyLevel,
        isDefault,
        applyToAllSubscriptions,
      );
      return;
    }

    if (!editor.id && setupKind === "topic_provisioning") {
      await beginNtfyProvisioning(
        name,
        notificationSourceNameNormalized,
        privacyLevel,
        isDefault,
        applyToAllSubscriptions,
      );
      return;
    }

    const fields = providerFields(provider);
    /** @type {Record<string, string>} */
    const suppliedConfiguration = {};
    for (const field of fields) {
      const key = String(property(field, "key") || "");
      const input = /** @type {HTMLInputElement | null} */ (form.querySelector(`[data-provider-field="${key}"]`));
      const value = input?.value.trim() || "";
      if (value) {
        suppliedConfiguration[key] = value;
      }
    }

    const replacingConfiguration = Object.keys(suppliedConfiguration).length > 0;
    if (!editor.id || replacingConfiguration) {
      const missing = fields.find(
        (/** @type {any} */ field) => booleanValue(property(field, "required"))
          && !suppliedConfiguration[String(property(field, "key"))],
      );
      if (missing) {
        showToast(`请填写${property(missing, "label") || "必填配置"}`);
        return;
      }
    }

    const configuration = replacingConfiguration ? suppliedConfiguration : undefined;

    const body = editor.id
      ? { name, notificationSourceName: notificationSourceNameNormalized, configuration, privacyLevel, enabled, isDefault }
      : { name, notificationSourceName: notificationSourceNameNormalized, provider, configuration, privacyLevel, isDefault };
    state.busy = true;
    render();
    try {
      const savedChannel = await request(
        editor.id ? `Subscriptions/Channels/${encodeURIComponent(editor.id)}` : "Subscriptions/Channels",
        editor.id ? "PUT" : "POST",
        body,
      );
      let applicationMessage = "";
      if (applyToAllSubscriptions) {
        try {
          const updated = await applyChannelToAllSubscriptions(String(property(savedChannel, "id") || editor.id || ""));
          applicationMessage = `；${channelApplicationMessage(updated)}`;
        } catch {
          applicationMessage = "；渠道已保存，但批量应用失败";
        }
      }
      state.channelEditor = null;
      if (editor.id) {
        showToast(`渠道已更新，当前为${privacyLabel(privacyLevel)}${applicationMessage}`);
      } else {
        const savedChannelId = property(savedChannel, "id");
        try {
          await request(`Subscriptions/Channels/${encodeURIComponent(savedChannelId)}/Test`, "POST", undefined, false);
          showToast(`渠道已创建，测试通知已发送${applicationMessage}`);
        } catch (error) {
          showToast(`渠道已创建；${safeProviderError(error)}${applicationMessage}`);
        }
      }
    } catch {
      showToast("渠道保存失败，请检查凭据、地址和权限设置");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {string} channelId */
  async function testChannel(channelId) {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/Channels/${encodeURIComponent(channelId)}/Test`, "POST", undefined, false);
      showToast("测试通知已发送");
    } catch (error) {
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {string} channelId */
  async function deleteChannel(channelId) {
    if (state.busy) {
      return;
    }

    if (state.confirmDeleteChannelId !== channelId) {
      state.confirmDeleteChannelId = channelId;
      render();
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/Channels/${encodeURIComponent(channelId)}`, "DELETE", undefined, false);
      state.confirmDeleteChannelId = null;
      if (state.channelEditor?.id === channelId) {
        state.channelEditor = null;
      }
      showToast("渠道已删除，历史投递记录已保留");
    } catch {
      showToast("渠道删除失败");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /**
   * @param {string} name
   * @param {string} label
   * @param {string} value
   * @param {string} [type]
   */
  function formField(name, label, value, type = "text") {
    const wrapper = element("label", "jfs-field");
    wrapper.append(element("span", "jfs-field-label", label));
    const input = element("input", "jfs-input");
    input.name = name;
    input.type = type;
    input.value = value;
    wrapper.append(input);
    return wrapper;
  }

  /** @param {string} name @param {string} label @param {boolean} checked */
  function checkboxField(name, label, checked) {
    const wrapper = element("label", "jfs-check");
    const input = element("input", null);
    input.type = "checkbox";
    input.name = name;
    input.checked = checked;
    wrapper.append(input, element("span", null, label));
    return wrapper;
  }

  /** @param {HTMLElement} card */
  function renderChannelEditor(card) {
    const editor = state.channelEditor;
    if (!editor) {
      return;
    }

    const editorHeading = element(
      "h4",
      "jfs-subheading jfs-channel-editor-heading",
      editor.id ? `编辑 ${providerLabel(editor.provider)}` : "添加通知渠道",
    );
    editorHeading.tabIndex = -1;
    card.append(editorHeading);
    const pairing = state.channelSetup;
    if (pairing?.status === "provisioned" && pairing.provider === "ntfy") {
      card.append(element(
        "div",
        "jfs-callout",
        pairing.requiresReprovisioning
          ? "管理员已经更换 ntfy 服务器。请删除此渠道并重新添加，旧订阅地址不会被自动改写。"
          : "ntfy 渠道已创建。服务器主页公开不会列出你的 Topic；Topic 相当于接收密钥，请不要转发给其他人。可在多台自己的设备上订阅。",
      ));
      card.append(element("h5", "jfs-subheading", "第 1 步：安装 ntfy App"));
      const downloadGrid = element("div", "jfs-download-grid");
      if (pairing.androidDownloadUrl) {
        downloadGrid.append(createNtfyDownloadCard(
          "Android",
          pairing.androidDownloadUrl,
          "扫描后从管理员提供的国内地址下载 APK。",
          "下载 Android APK",
        ));
      }
      if (pairing.iosDownloadUrl) {
        downloadGrid.append(createNtfyDownloadCard(
          "iPhone / iPad",
          pairing.iosDownloadUrl,
          "扫描后在 App Store 安装 ntfy。",
          "打开 App Store",
        ));
      }
      card.append(downloadGrid);
      card.append(element(
        "div",
        "jfs-muted",
        "Android 首次直接安装 APK 时，系统可能要求允许浏览器安装未知应用。安装完成后可关闭该权限。",
      ));
      card.append(element("h5", "jfs-subheading", "第 2 步：订阅此渠道"));
      card.append(createLocalQrImage(pairing.androidDeepLink, "ntfy Android 一键订阅二维码"));
      card.append(element("div", "jfs-muted jfs-qr-status", "Android 手机安装 ntfy 后扫描二维码即可订阅"));
      card.append(element("div", "jfs-field-label", "服务器地址"));
      card.append(element("code", "jfs-secret-value", pairing.serverUrl));
      card.append(element("div", "jfs-field-label", "Topic"));
      card.append(element("code", "jfs-secret-value", pairing.topic));
      const copyActions = element("div", "jfs-actions");
      const copyServer = element("button", "jfs-button jfs-button-secondary", "复制服务器地址");
      copyServer.type = "button";
      copyServer.addEventListener("click", () => void copyProvisioningText(pairing.serverUrl, "服务器地址已复制"));
      copyActions.append(copyServer);
      const copyTopic = element("button", "jfs-button jfs-button-secondary", "复制 Topic");
      copyTopic.type = "button";
      copyTopic.addEventListener("click", () => void copyProvisioningText(pairing.topic, "Topic 已复制"));
      copyActions.append(copyTopic);
      card.append(copyActions);
      card.append(element(
        "div",
        "jfs-muted",
        "Android：安装 ntfy 后点击“一键订阅”。iPhone：在 ntfy App 中先把服务器设为上面的地址，再添加 Topic。",
      ));
      const actions = element("div", "jfs-actions");
      const android = element("a", "jfs-button", "Android 一键订阅");
      android.href = pairing.androidDeepLink;
      actions.append(android);
      const web = element("a", "jfs-button jfs-button-secondary", "打开 ntfy 网页");
      web.href = pairing.webTopicUrl;
      web.target = "_blank";
      web.rel = "noopener noreferrer";
      actions.append(web);
      if (!pairing.requiresReprovisioning) {
        const test = element("button", "jfs-button jfs-button-secondary", "我已订阅，发送测试");
        test.type = "button";
        test.disabled = state.busy;
        test.addEventListener("click", () => void testChannel(pairing.channelId));
        actions.append(test);
      }
      const done = element("button", "jfs-button jfs-button-secondary", "完成");
      done.type = "button";
      done.addEventListener("click", () => {
        state.channelSetup = null;
        state.channelEditor = null;
        render();
      });
      actions.append(done);
      card.append(actions);
      return;
    }
    if (!editor.id && pairing) {
      const statusText = pairing.status === "expired"
        ? "二维码已过期，请取消后重新生成。"
        : pairing.status === "error"
          ? pairing.error || "查询扫码结果失败，请重试。"
          : "请使用微信扫描二维码并关注通知应用。识别到你的 WxPusher UID 后，渠道会自动保存。";
      card.append(element("div", "jfs-callout", statusText));
      if (pairing.status === "pending") {
        try {
          const qrUrl = new URL(pairing.qrCodeUrl);
          if (qrUrl.protocol === "https:" && qrUrl.hostname === "wxpusher.zjiecode.com") {
            const image = element("img", "jfs-qr");
            image.src = qrUrl.href;
            image.alt = "WxPusher 绑定二维码";
            image.referrerPolicy = "no-referrer";
            card.append(image);
          }
        } catch {
          card.append(element("div", "jfs-muted", "二维码地址无效，请取消后重试。"));
        }
        const expiresAt = formatDateTime(pairing.expiresAt);
        card.append(element(
          "div",
          "jfs-muted jfs-qr-status",
          expiresAt ? `等待扫码；二维码有效至 ${expiresAt}` : "等待扫码确认",
        ));
        scheduleChannelSetupPoll(pairing.pollAfterSeconds);
      }

      const pairingActions = element("div", "jfs-actions");
      if (pairing.status === "error") {
        const retry = element("button", "jfs-button", "重试查询");
        retry.type = "button";
        retry.addEventListener("click", () => {
          pairing.status = "pending";
          pairing.error = null;
          render();
          void pollChannelSetup();
        });
        pairingActions.append(retry);
      }
      const cancelPairing = element("button", "jfs-button jfs-button-secondary", "取消绑定");
      cancelPairing.type = "button";
      cancelPairing.addEventListener("click", () => {
        void cancelChannelSetup(true).then(() => {
          state.channelEditor = null;
          render();
        });
      });
      pairingActions.append(cancelPairing);
      card.append(pairingActions);
      return;
    }
    if (!editor.id) {
      card.append(element(
        "div",
        "jfs-callout",
        "配置步骤：选择渠道 → 确认隐私预览 → 填写凭据或完成扫码 → 自动发送固定测试消息。测试结果会显示在渠道健康状态中。",
      ));
    }
    if (editor.id && editor.configHint) {
      card.append(element("div", "jfs-muted", `当前目标：${editor.configHint}。URL 和认证留空会保留现有加密配置。`));
    }

    const form = element("form", "jfs-form");
    const nameField = formField("channelName", "渠道名称", editor.name);
    const nameInput = /** @type {HTMLInputElement} */ (nameField.querySelector("input"));
    form.append(nameField);
    const sourceNameField = formField(
      "channelNotificationSourceName",
      "通知名称",
      editor.notificationSourceName,
    );
    const sourceNameInput = /** @type {HTMLInputElement} */ (sourceNameField.querySelector("input"));
    sourceNameInput.maxLength = 32;
    sourceNameInput.placeholder = "Jellyfin";
    sourceNameField.append(element(
      "span",
      "jfs-muted",
      "显示在通知标题开头；例如填写“我的影院”，标题将显示为“我的影院 演员订阅”。",
    ));
    form.append(sourceNameField);
    let providerSelect = null;
    if (!editor.id) {
      const providerWrapper = element("label", "jfs-field");
      providerWrapper.append(element("span", "jfs-field-label", "渠道类型"));
      providerSelect = element("select", "jfs-select");
      providerSelect.name = "channelProvider";
      const providers = visibleProviders();
      for (const descriptor of providers) {
        const value = String(property(descriptor, "key"));
        const displayName = property(descriptor, "displayName") || value;
        const available = booleanValue(property(descriptor, "available"));
        let optionLabel = value.toLowerCase() === "ntfy"
          ? `${displayName}（推荐 · 配置最简单）`
          : displayName;
        if (!available) {
          optionLabel += "（管理员尚未配置）";
        }
        const option = element("option", null, optionLabel);
        option.value = value;
        option.disabled = !available;
        option.selected = value === editor.provider;
        providerSelect.append(option);
      }
      providerWrapper.append(providerSelect);
      const adminSetupProviders = providers
        .filter((/** @type {any} */ descriptor) => (
          String(property(descriptor, "availabilityReason") || "") === "admin_setup_required"
        ))
        .map((/** @type {any} */ descriptor) => property(descriptor, "displayName") || property(descriptor, "key"));
      if (adminSetupProviders.length > 0) {
        providerWrapper.append(element(
          "span",
          "jfs-muted",
          `${adminSetupProviders.join("、")} 尚未由管理员配置；请先在控制台 → 插件 → Jellyfin SubNotify 中完成服务器级配置。`,
        ));
      }
      form.append(providerWrapper);
    }
    const providerFieldHost = element("div", null);
    form.append(providerFieldHost);
    let previousProvider = providerSelect?.value || editor.provider;
    /** @type {HTMLButtonElement | null} */
    let saveButton = null;
    const renderProviderFields = () => {
      providerFieldHost.replaceChildren();
      const currentProvider = providerSelect?.value || editor.provider;
      const setupKind = providerSetupKind(currentProvider);
      if (!editor.id && setupKind === "qr_pairing") {
        providerFieldHost.append(element(
          "div",
          "jfs-callout",
          "无需填写 UID。下一步会生成 WxPusher 二维码；扫码后仅把你的 UID 加密保存到当前 Jellyfin 账号。",
        ));
      }
      if (!editor.id && setupKind === "topic_provisioning") {
        providerFieldHost.append(element(
          "div",
          "jfs-callout",
          "推荐新手使用：管理员已配置好推送服务，你无需申请第三方账号、Token 或填写 ntfy Topic。生成渠道后安装 ntfy App，再扫描订阅二维码即可接收通知。",
        ));
      }
      for (const descriptor of providerFields(currentProvider)) {
        const key = String(property(descriptor, "key"));
        const required = booleanValue(property(descriptor, "required"));
        const label = String(property(descriptor, "label") || key)
          + (editor.id && required ? "（填写后替换，留空保留）" : "");
        const field = formField(
          `provider_${key}`,
          label,
          "",
          property(descriptor, "inputType") || "text",
        );
        const input = /** @type {HTMLInputElement} */ (field.querySelector("input"));
        input.dataset.providerField = key;
        input.placeholder = property(descriptor, "placeholder") || "";
        input.required = !editor.id && required;
        if (booleanValue(property(descriptor, "secret"))) {
          input.autocomplete = "new-password";
        }

        const helpText = property(descriptor, "helpText");
        if (helpText) {
          field.append(element("span", "jfs-muted", helpText));
        }

        providerFieldHost.append(field);
      }

      if (!editor.id && nameInput.value === providerLabel(previousProvider)) {
        nameInput.value = providerLabel(currentProvider);
      }

      if (!editor.id && setupKind !== "form" && previousProvider !== currentProvider) {
        privacy.value = "1";
        renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
      }

      if (saveButton && !editor.id) {
        saveButton.textContent = setupKind === "qr_pairing"
          ? "生成绑定二维码"
          : setupKind === "topic_provisioning" ? "生成 ntfy 订阅" : "创建渠道";
      }

      previousProvider = currentProvider;
    };
    const privacyWrapper = element("label", "jfs-field");
    privacyWrapper.append(element("span", "jfs-field-label", "通知内容"));
    const privacy = element("select", "jfs-select");
    privacy.name = "channelPrivacy";
    for (const [value, label] of [["0", "标准通知"], ["1", "隐私通知"]]) {
      const option = element("option", null, label);
      option.value = value;
      option.selected = Number(value) === editor.privacyLevel;
      privacy.append(option);
    }
    privacyWrapper.append(privacy);
    form.append(privacyWrapper);
    const privacyPreview = element("div", "jfs-notification-preview");
    privacyPreview.setAttribute("role", "status");
    privacyPreview.setAttribute("aria-live", "polite");
    renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
    privacy.addEventListener("change", () => {
      renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
    });
    sourceNameInput.addEventListener("input", () => {
      renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
    });
    providerSelect?.addEventListener("change", renderProviderFields);
    renderProviderFields();
    form.append(privacyPreview);
    form.append(element(
      "div",
      "jfs-muted",
      "“发送测试”固定发送无媒体信息的安全消息；隐私等级只作用于订阅命中的真实入库通知。保存后请以渠道卡片上的等级徽标为准。",
    ));
    form.append(checkboxField("channelDefault", "作为默认通知渠道", editor.isDefault));
    form.append(checkboxField(
      "channelApplyToAllSubscriptions",
      "应用到所有已订阅",
      false,
    ));
    form.append(element(
      "div",
      "jfs-muted",
      "保存后会把此渠道加入当前账号的全部现有订阅，保留已选的其他渠道；不影响其他用户或以后新建的订阅。",
    ));
    if (editor.id) {
      form.append(checkboxField("channelEnabled", "启用此渠道", editor.enabled));
    }

    const actions = element("div", "jfs-actions");
    const saveLabel = editor.id
      ? "保存渠道"
      : providerSetupKind(providerSelect?.value || editor.provider) === "qr_pairing"
        ? "生成绑定二维码"
        : providerSetupKind(providerSelect?.value || editor.provider) === "topic_provisioning"
          ? "生成 ntfy 订阅"
          : "创建渠道";
    const save = element("button", "jfs-button", saveLabel);
    saveButton = save;
    save.type = "submit";
    save.disabled = state.busy;
    actions.append(save);
    const cancel = element("button", "jfs-button jfs-button-secondary", "取消");
    cancel.type = "button";
    cancel.addEventListener("click", () => {
      void cancelChannelSetup(true);
      state.channelEditor = null;
      render();
    });
    actions.append(cancel);
    form.append(actions);
    form.addEventListener("submit", (/** @type {SubmitEvent} */ event) => {
      event.preventDefault();
      void saveChannel(form);
    });
    card.append(form);
  }

  /** @param {HTMLElement} card */
