  const ROOT_ID = "jellyfin-subscriptions-enhancer-root";
  const STYLE_ID = "jellyfin-subscriptions-enhancer-style";
  const TARGET_LIBRARY = "Library";
  const SCOPE_LIBRARY = "Library";
  const TARGET_ACTOR = "Actor";
  const TARGET_TAG = "Tag";
  const SCOPE_ALL = "AllAuthorizedLibraries";
  const DELIVERY_PAGE_SIZE = 20;
  // qrcode-generator is injected by scripts/build.mjs before the ordered modules.
  // @ts-ignore
  const qrCodeFactory = qrcode;
  /** @type {any} */
  const state = {
    mounted: false,
    mounting: false,
    userId: null,
    open: false,
    busy: false,
    subscriptions: [],
    deliveries: [],
    deliveryView: "main",
    deliveryPage: 0,
    deliveryPageRows: [],
    deliveryPageHasNext: false,
    deliveryPageLoading: false,
    channels: [],
    providers: [],
    libraries: [],
    context: null,
    channelEditor: null,
    channelSetup: null,
    channelSetupTimer: null,
    subscriptionEditor: null,
    confirmDeleteChannelId: null,
    subscriptionCategory: "actor",
    subscriptionFilter: "",
    nativeMenuContext: null,
  };

  /** @returns {any} */
  function getApiClient() {
    return /** @type {any} */ (window).ApiClient ?? null;
  }

  /** @param {unknown} value */
  function normalizeId(value) {
    const text = String(value ?? "").trim().toLowerCase();
    return /^[0-9a-f-]{32,36}$/.test(text) ? text.replaceAll("-", "") : text;
  }

  /**
   * Jellyfin's server JSON serializer currently emits PascalCase while some
   * installations and test doubles use camelCase. Accept both without tying
   * the enhancer to a global serializer setting.
   * @param {any} value
   * @param {string} name
   * @returns {any}
   */
  function property(value, name) {
    if (!value) {
      return undefined;
    }

    const pascalName = `${name.charAt(0).toUpperCase()}${name.slice(1)}`;
    return value[name] ?? value[pascalName];
  }

  function currentUserId() {
    const client = getApiClient();
    return typeof client?.getCurrentUserId === "function" ? client.getCurrentUserId() : null;
  }

  /**
   * @param {string} path
   * @param {string} [method]
   * @param {any} [body]
   * @param {boolean} [expectsJson]
   * @returns {Promise<any>}
   */
  async function request(path, method = "GET", body = undefined, expectsJson = true) {
    const client = getApiClient();
    if (!client || typeof client.getUrl !== "function" || typeof client.ajax !== "function") {
      throw new Error("api_client_unavailable");
    }

    /** @type {any} */
    const options = {
      type: method,
      url: client.getUrl(path),
    };
    if (expectsJson) {
      options.dataType = "json";
    }
    if (body !== undefined) {
      options.contentType = "application/json";
      options.data = JSON.stringify(body);
    }

    return client.ajax(options);
  }

  function getHashParameters() {
    const questionMark = location.hash.indexOf("?");
    return new URLSearchParams(questionMark >= 0 ? location.hash.slice(questionMark + 1) : "");
  }

  /**
   * @param {URLSearchParams} parameters
   * @param {string} name
   */
  function getParameterIgnoreCase(parameters, name) {
    const wanted = name.toLowerCase();
    for (const [key, value] of parameters.entries()) {
      if (key.toLowerCase() === wanted) {
        return value;
      }
    }

    return null;
  }

  /** @param {string} itemId */
  async function getItem(itemId) {
    const userId = currentUserId();
    if (!userId || !itemId) {
      return null;
    }

    const client = getApiClient();
    return typeof client?.getItem === "function"
      ? client.getItem(userId, itemId)
      : request(`Users/${encodeURIComponent(userId)}/Items/${encodeURIComponent(itemId)}`);
  }

  /** @param {string} itemId */
  async function resolveItemLibrary(itemId) {
    const userId = currentUserId();
    if (!userId || !itemId) {
      return null;
    }

    try {
      const ancestors = await request(
        `Items/${encodeURIComponent(itemId)}/Ancestors?userId=${encodeURIComponent(userId)}`,
      );
      const library = Array.isArray(ancestors)
        ? ancestors.find((/** @type {any} */ item) => property(item, "type") === "CollectionFolder")
        : null;
      return library
        ? { id: property(library, "id"), name: property(library, "name") || "当前媒体库" }
        : null;
    } catch {
      return null;
    }
  }

  async function resolvePageContext() {
    const userId = currentUserId();
    if (!userId) {
      return null;
    }

    const parameters = getHashParameters();
    const explicitTag = getParameterIgnoreCase(parameters, "tag");
    if (explicitTag) {
      const libraryId = getParameterIgnoreCase(parameters, "topParentId");
      const library = libraryId ? await getItem(libraryId).catch(() => null) : null;
      return {
        kind: "tag",
        id: explicitTag.trim().toUpperCase(),
        name: explicitTag.trim(),
        libraryId: property(library, "id") || null,
        libraryName: property(library, "name") || null,
      };
    }

    const itemId = getParameterIgnoreCase(parameters, "id");
    if (itemId) {
      try {
        const item = await getItem(itemId);
        if (!item) {
          return null;
        }

        if (property(item, "type") === "Person") {
          const libraryId = getParameterIgnoreCase(parameters, "topParentId");
          const library = libraryId ? await getItem(libraryId).catch(() => null) : null;
          return {
            kind: "actor",
            id: property(item, "id"),
            name: property(item, "name") || "演员",
            libraryId: property(library, "id") || null,
            libraryName: property(library, "name") || null,
          };
        }

        const people = Array.isArray(property(item, "people"))
          ? property(item, "people")
              .filter((/** @type {any} */ person) => property(person, "type") === "Actor" && property(person, "id"))
              .map((/** @type {any} */ person) => ({ id: property(person, "id"), name: property(person, "name") || "演员" }))
          : [];
        const tags = Array.isArray(property(item, "tags"))
          ? property(item, "tags")
              .map((/** @type {any} */ tag) => String(tag || "").trim())
              .filter(Boolean)
              .map((/** @type {string} */ tag) => ({ id: tag.toUpperCase(), name: tag }))
          : [];
        const library = await resolveItemLibrary(property(item, "id"));
        return {
          kind: "item",
          id: property(item, "id"),
          name: property(item, "name") || "当前媒体",
          people,
          tags,
          libraryId: library?.id || null,
          libraryName: library?.name || null,
        };
      } catch {
        return null;
      }
    }

    const libraryId = getParameterIgnoreCase(parameters, "topParentId");
    if (!libraryId) {
      return null;
    }

    try {
      const item = await getItem(libraryId);
      if (!item || property(item, "type") !== "CollectionFolder") {
        return null;
      }

      return { kind: "library", id: property(item, "id"), name: property(item, "name") || "当前媒体库" };
    } catch {
      return null;
    }
  }

  async function loadLibraries() {
    const userId = currentUserId();
    if (!userId) {
      return [];
    }

    try {
      const response = await request(`Users/${encodeURIComponent(userId)}/Views`);
      const items = property(response, "items");
      return Array.isArray(items)
        ? items
            .filter((item) => property(item, "type") === "CollectionFolder")
            .map((item) => ({ id: property(item, "id"), name: property(item, "name") || "媒体库" }))
        : [];
    } catch {
      return [];
    }
  }

  function installStyles() {
    if (document.getElementById(STYLE_ID)) {
      return;
    }

    const style = document.createElement("style");
    style.id = STYLE_ID;
    style.textContent = `
      #${ROOT_ID} { position: fixed; inset: 0; z-index: 12000; pointer-events: none; font-family: inherit; }
      #${ROOT_ID} * { box-sizing: border-box; }
      .jfs-backdrop { pointer-events: auto; position: absolute; inset: 0; background: rgba(0,0,0,.55); display: flex; justify-content: flex-end; }
      .jfs-panel { width: min(440px, 100vw); height: 100%; overflow: auto; background: #181818; color: #fff; padding: 24px; box-shadow: -12px 0 36px rgba(0,0,0,.45); }
      .jfs-header { display: flex; align-items: center; justify-content: space-between; gap: 16px; margin-bottom: 20px; }
      .jfs-title { margin: 0; font-size: 1.7rem; }
      .jfs-close { border: 0; border-radius: 50%; width: 40px; height: 40px; background: #333; color: #fff; cursor: pointer; font-size: 1.3rem; }
      .jfs-card { border: 1px solid #3a3a3a; border-radius: 12px; padding: 16px; margin: 0 0 14px; background: #222; }
      .jfs-card-title { margin: 0 0 8px; font-size: 1.05rem; }
      .jfs-muted { color: #bbb; line-height: 1.45; }
      .jfs-row { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
      .jfs-button { border: 0; border-radius: 8px; padding: 10px 14px; background: #00a4dc; color: #fff; font: inherit; font-weight: 700; cursor: pointer; }
      .jfs-button[disabled] { opacity: .55; cursor: wait; }
      .jfs-button-secondary { background: #444; }
      .jfs-button-danger { background: #9f2f2f; }
      .jfs-list { display: grid; gap: 10px; margin-top: 12px; }
      .jfs-item { border-top: 1px solid #3a3a3a; padding-top: 12px; }
      .jfs-inline-editor { margin-top: 14px; border: 1px solid #46545a; border-radius: 10px; padding: 14px; background: #1b1f21; }
      .jfs-actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 12px; }
      .jfs-form { display: grid; gap: 14px; margin-top: 14px; }
      .jfs-field { display: grid; gap: 6px; }
      .jfs-field-label { color: #ddd; font-size: .92rem; font-weight: 700; }
      .jfs-input, .jfs-select { width: 100%; min-height: 42px; border: 1px solid #555; border-radius: 7px; padding: 9px 11px; background: #111; color: #fff; font: inherit; }
      .jfs-check { display: flex; align-items: center; gap: 9px; color: #ddd; }
      .jfs-check input { width: 18px; height: 18px; }
      .jfs-badge { display: inline-block; border-radius: 999px; padding: 3px 8px; margin: 4px 5px 0 0; background: #3a3a3a; color: #ddd; font-size: .8rem; }
      .jfs-badge-recommended { background: #075b45; color: #d6fff1; }
      .jfs-callout { border-left: 3px solid #00a4dc; padding: 10px 12px; margin: 10px 0; background: #1a3038; color: #ddd; line-height: 1.45; }
      .jfs-notification-preview { border: 1px solid #46545a; border-radius: 10px; padding: 12px 14px; margin: 0; background: linear-gradient(145deg, #202a2e, #192125); color: #f4f4f4; }
      .jfs-preview-label { margin-bottom: 9px; color: #9fcfe0; font-size: .78rem; font-weight: 700; letter-spacing: .02em; }
      .jfs-preview-title { display: block; margin-bottom: 5px; font-size: .98rem; }
      .jfs-preview-body { color: #f1f1f1; line-height: 1.45; }
      .jfs-preview-note { margin-top: 9px; padding-top: 9px; border-top: 1px solid #3b484d; color: #b9c4c8; font-size: .82rem; line-height: 1.45; }
      .jfs-download-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(240px, 100%), 1fr)); gap: 12px; margin: 10px 0; }
      .jfs-download-card { min-width: 0; border: 1px solid #46545a; border-radius: 10px; padding: 12px; background: #192125; }
      .jfs-download-card .jfs-subheading { margin-top: 0; text-align: center; }
      .jfs-download-card .jfs-qr { width: min(220px, 100%); }
      .jfs-download-card .jfs-actions { justify-content: center; }
      .jfs-qr { display: block; width: min(280px, 100%); aspect-ratio: 1; margin: 14px auto; border: 8px solid #fff; border-radius: 10px; background: #fff; }
      .jfs-qr-status { text-align: center; }
      .jfs-secret-value { display: block; overflow-wrap: anywhere; margin: 6px 0 12px; border-radius: 6px; padding: 10px; background: #111; color: #d8f5ff; user-select: all; }
      .jfs-subheading { margin: 16px 0 6px; font-size: 1rem; }
      .jfs-channel-editor-heading { scroll-margin-top: 16px; }
      .jfs-subscription-editor-heading { scroll-margin-top: 16px; }
      .jfs-channel-editor-heading:focus-visible, .jfs-subscription-editor-heading:focus-visible { border-radius: 4px; outline: 2px solid #00a4dc; outline-offset: 4px; }
      .jfs-targets { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 10px; }
      .jfs-target-button { border: 1px solid #555; border-radius: 999px; padding: 7px 11px; background: #303030; color: #fff; font: inherit; cursor: pointer; }
      .jfs-target-button[data-active="true"] { border-color: #00a4dc; background: #064d66; }
      .jfs-menu-entry { margin-left: 4px; min-width: 40px; height: 40px; border: 0; border-radius: 50%; background: transparent; color: inherit; font: inherit; cursor: pointer; }
      .jfs-toast { pointer-events: none; position: absolute; left: 50%; bottom: 88px; transform: translateX(-50%); border-radius: 8px; padding: 12px 18px; color: #fff; background: #222; box-shadow: 0 6px 24px rgba(0,0,0,.45); }
      @media (max-width: 520px) { .jfs-panel { padding: 18px; } }
    `;
    document.head.append(style);
  }

  /**
   * @param {string} tagName
   * @param {string | null} className
   * @param {string | null} [text]
   * @returns {any}
   */
  function element(tagName, className, text = null) {
    /** @type {any} */
    const node = document.createElement(tagName);
    if (className) {
      node.className = className;
    }

    if (text !== null) {
      node.textContent = text;
    }

    return node;
  }

  /** @param {string} payload @param {string} alt */
  function createLocalQrImage(payload, alt) {
    const code = qrCodeFactory(0, "M");
    code.addData(payload);
    code.make();
    const image = element("img", "jfs-qr");
    image.src = code.createDataURL(5, 8);
    image.alt = alt;
    return image;
  }

  /** @param {string} message */
  function showToast(message) {
    const root = document.getElementById(ROOT_ID);
    if (!root) {
      return;
    }

    root.querySelector(".jfs-toast")?.remove();
    const toast = element("div", "jfs-toast", message);
    toast.setAttribute("role", "status");
    toast.setAttribute("aria-live", "polite");
    root.append(toast);
    window.setTimeout(() => toast.remove(), 2600);
  }

  /** @param {unknown} value */
  function booleanValue(value) {
    return value === true || value === 1 || String(value).toLowerCase() === "true";
  }

  /** @param {unknown} value */
  function privacyLabel(value) {
    const numeric = privacyValue(value);
    if (numeric === 0) {
      return "标准通知";
    }

    return "隐私通知";
  }

  /** @param {unknown} value */
  function privacyValue(value) {
    const text = String(value ?? "").toLowerCase();
    if (value === 0 || text === "0" || text === "full") {
      return 0;
    }

    return 1;
  }

  /** @param {unknown} value */
  function notificationSourceName(value) {
    const normalized = String(value ?? "").trim().replace(/\s+/g, " ");
    return normalized || "Jellyfin";
  }

  /** @param {unknown} value @param {unknown} sourceName */
  function privacyPreviewModel(value, sourceName) {
    const title = `${notificationSourceName(sourceName)} 演员订阅`;
    if (privacyValue(value) === 0) {
      return {
        title,
        body: "示例演员上架了《示例影片》",
        note: "会显示订阅对象、媒体标题和 Jellyfin 详情链接。标签或媒体库命中时还会附带演员。",
      };
    }

    return {
      title,
      body: "你订阅的演员有新内容上架",
      note: "不会显示订阅名称、媒体标题、演员、图片或链接。",
    };
  }

  /**
   * @param {HTMLElement} container
   * @param {unknown} value
   * @param {unknown} sourceName
   */
  function renderPrivacyPreview(container, value, sourceName) {
    const preview = privacyPreviewModel(value, sourceName);
    container.replaceChildren(
      element("div", "jfs-preview-label", "效果预览 · 演员订阅命中示例"),
      element("strong", "jfs-preview-title", preview.title),
      element("div", "jfs-preview-body", preview.body),
      element("div", "jfs-preview-note", preview.note),
    );
  }

  /** @param {unknown} value */
  function healthLabel(value) {
    const status = String(value || "unknown").toLowerCase();
    if (status === "healthy") {
      return "渠道正常";
    }

    if (status === "error") {
      return "渠道异常";
    }

    if (status === "disabled") {
      return "已停用";
    }

    return "尚未验证";
  }

  /** @param {unknown} value */
  function deliveryStatusLabel(value) {
    const numeric = Number(value);
    const normalized = String(value || "").toLowerCase();
    if (numeric === 0 || normalized === "pending") return "等待投递";
    if (numeric === 1 || normalized === "sending") return "正在投递";
    if (numeric === 2 || normalized === "sent") return "已发送";
    if (numeric === 3 || normalized === "retry") return "等待重试";
    if (numeric === 4 || normalized === "failed") return "投递失败";
    if (numeric === 5 || normalized === "skipped") return "已跳过";
    return "未知状态";
  }

  /** @param {unknown} code */
  function deliveryErrorLabel(code) {
    const value = String(code || "");
    /** @type {Record<string, string>} */
    const messages = {
      access_denied: "发送前权限复核未通过",
      media_unavailable: "媒体已不存在或元数据不可用",
      channel_unavailable: "通知渠道已停用或删除",
      provider_unavailable: "通知渠道类型当前不可用",
      subscriptions_no_longer_match: "订阅规则已变化，不再匹配",
      invalid_channel_configuration: "通知渠道配置无法读取",
      invalid_delivery_item: "投递记录缺少有效媒体信息",
      user_not_allowed: "管理员已停用此用户的订阅权限",
      dispatch_lease_expired: "上次投递被中断，系统已自动恢复",
      dispatch_unexpected_error: "投递发生临时内部错误",
    };
    return messages[value] || (value ? safeProviderError({ detail: value }) : "");
  }

  /** @param {unknown} value */
  function formatDateTime(value) {
    if (!value) {
      return null;
    }

    const date = new Date(String(value));
    return Number.isNaN(date.getTime()) ? null : date.toLocaleString();
  }

  /** @param {unknown} error */
  function safeErrorCode(error) {
    let code = property(error, "detail") || property(property(error, "responseJSON"), "detail");
    if (!code && typeof property(error, "responseText") === "string") {
      try {
        code = property(JSON.parse(property(error, "responseText")), "detail");
      } catch {
        code = null;
      }
    }

    return String(code || "");
  }

  /** @param {unknown} error */
  function safeProviderError(error) {
    const value = safeErrorCode(error);
    if (value.includes("timeout") || value.includes("transport") || value.includes("dns")) {
      return "连接目标服务失败，请稍后重试";
    }

    if (value.includes("http_429")) {
      return "目标服务请求过于频繁，请稍后重试";
    }

    if (value === "invalid_serverchan_sendkey" || value === "serverchan_code_40001") {
      return "Server酱 SendKey 无效或已失效";
    }

    if (value === "invalid_pushplus_token" || value === "pushplus_code_903") {
      return "PushPlus Token 无效或已失效";
    }

    if (value.startsWith("serverchan_code_")) {
      return `Server酱拒绝请求（${value}）`;
    }

    if (value.startsWith("pushplus_code_")) {
      return `PushPlus拒绝请求（${value}）`;
    }

    if (value.startsWith("feishu_code_")) {
      return `飞书拒绝请求（${value}）`;
    }

    if (value === "wxpusher_admin_not_configured") {
      return "管理员尚未配置 WxPusher 应用，或应用凭据已被移除";
    }

    if (value === "invalid_wxpusher_uid" || value === "wxpusher_scan_invalid_uid") {
      return "WxPusher 用户绑定无效，请删除渠道后重新扫码";
    }

    if (value.startsWith("wxpusher_recipient_code_")) {
      return `WxPusher 未能投递给当前用户（${value}），请重新扫码绑定`;
    }

    if (value.startsWith("wxpusher_")) {
      return `WxPusher 请求失败（${value}）`;
    }

    if (value === "ntfy_admin_not_configured") {
      return "管理员尚未配置 ntfy 服务器和发布 Token";
    }

    if (value === "ntfy_server_changed_reprovision_required") {
      return "管理员已更换 ntfy 服务器，请删除此渠道后重新开通";
    }

    if (value === "invalid_ntfy_channel") {
      return "ntfy Topic 配置无效，请删除此渠道后重新开通";
    }

    if (value === "ntfy_http_401" || value === "ntfy_http_403") {
      return "ntfy 发布 Token 无效或没有 jfs-* 写入权限";
    }

    if (value.startsWith("ntfy_")) {
      return `ntfy 请求失败（${value}）`;
    }

    return "测试失败，请检查凭据、额度和目标服务状态";
  }

  /** @param {unknown} error */
  function safeSubscriptionError(error) {
    const value = safeErrorCode(error);
    /** @type {Record<string, string>} */
    const messages = {
      actor_not_accessible_in_scope: "该演员在所选媒体库中没有可访问媒体；请选择演员实际所在的媒体库，或改为全部授权媒体库",
      tag_not_accessible_in_scope: "所选媒体库中没有可访问的同名标签；请选择正确媒体库或全部授权媒体库",
      scope_library_not_accessible: "当前账号无权访问所选媒体库",
      library_not_accessible: "当前账号无权订阅该媒体库",
      library_scope_mismatch: "订阅目标与所选媒体库不一致",
      item_not_accessible: "当前账号已无法访问对应媒体",
      user_not_found: "无法确认当前 Jellyfin 用户身份",
      media_access_adapter_pending: "当前 Jellyfin 版本的权限适配尚未就绪",
    };
    return messages[value] || "操作失败，请检查媒体库范围和通知渠道权限";
  }

  /** @param {unknown} value */
  function providerLabel(value) {
    const key = String(value).toLowerCase();
    const descriptor = state.providers.find(
      (/** @type {any} */ provider) => String(property(provider, "key")).toLowerCase() === key,
    );
    return property(descriptor, "displayName") || key || "通知渠道";
  }

  function availableProviders() {
    return state.providers.filter(
      (/** @type {any} */ provider) => booleanValue(property(provider, "available")),
    );
  }

  function visibleProviders() {
    return state.providers.filter((/** @type {any} */ provider) => {
      if (!booleanValue(property(provider, "implemented"))) {
        return false;
      }

      return String(property(provider, "availabilityReason") || "") !== "provider_not_allowed";
    });
  }

  /** @param {string} providerKey */
  function providerFields(providerKey) {
    const descriptor = state.providers.find(
      (/** @type {any} */ provider) => normalizeId(property(provider, "key")) === normalizeId(providerKey),
    );
    const fields = property(descriptor, "configurationFields");
    return Array.isArray(fields) ? fields : [];
  }

  /** @param {string} providerKey */
  function providerSetupKind(providerKey) {
    const descriptor = state.providers.find(
      (/** @type {any} */ provider) => normalizeId(property(provider, "key")) === normalizeId(providerKey),
    );
    return String(property(descriptor, "setupKind") || "form").toLowerCase();
  }

  /**
   * @param {any} subscription
   * @param {string} libraryId
   */
