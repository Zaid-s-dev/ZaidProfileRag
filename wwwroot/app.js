(function () {
  const API_URL = "/api/about/ask";
  const MAX_LENGTH = 500;

  const chatForm = document.getElementById("chat-form");
  const chatInput = document.getElementById("chat-input");
  const chatMessages = document.getElementById("chat-messages");
  const chatStatus = document.getElementById("chat-status");
  const sendButton = document.getElementById("send-button");
  const clearButton = document.getElementById("clear-chat");
  const charCount = document.getElementById("char-count");
  const yearEl = document.getElementById("year");
  const suggestedButtons = document.querySelectorAll(".chip[data-question]");
  const chatPopup = document.getElementById("chat-popup");
  const chatDialog = document.getElementById("chat-dialog");
  const chatCompose = document.querySelector(".chat-compose");
  const chatBackdrop = document.getElementById("chat-backdrop");
  const closeChatButton = document.getElementById("close-chat");
  const chatLayoutToggle = document.getElementById("chat-layout-toggle");
  const openChatButtons = document.querySelectorAll("[data-open-chat]");
  const themeToggle = document.getElementById("theme-toggle");
  const themeToggleIcon = document.getElementById("theme-toggle-icon");
  const themeToggleLabel = document.getElementById("theme-toggle-label");

  let conversationId = null;
  let isLoading = false;
  let lastFocusedElement = null;

  const CHAT_LAYOUT_KEY = "chat-layout";
  const LAYOUT_ICON_MODAL =
    '<svg class="chat-layout-icon" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true" focusable="false"><path fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" d="M9 4H4v5M15 4h5v5M9 20H4v-5M15 20h5v-5"/><path fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" d="M4 4l5 5M20 4l-5 5M4 20l5-5M20 20l-5-5"/></svg>';
  const LAYOUT_ICON_DOCK =
    '<svg class="chat-layout-icon" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true" focusable="false"><rect x="3" y="4" width="18" height="16" rx="2" fill="none" stroke="currentColor" stroke-width="1.75"/><rect x="12" y="12" width="7" height="6" rx="1" fill="none" stroke="currentColor" stroke-width="1.75"/></svg>';
  const CONTACT_REACH_OUT =
    "Want to reach Zaid directly? " +
    "[Email](mailto:zaid.s.dev@gmail.com) · " +
    "[WhatsApp](https://wa.me/923352996065) · " +
    "[Phone](tel:+923352996065) · " +
    "[LinkedIn](https://linkedin.com/in/zaid-s-dev)";

  function withContactDetails(message) {
    return `${message}\n\n${CONTACT_REACH_OUT}`;
  }

  function getChatLayout() {
    if (isMobileChat()) {
      return "docked";
    }
    const saved = localStorage.getItem(CHAT_LAYOUT_KEY);
    return saved === "modal" ? "modal" : "docked";
  }

  function applyChatLayout(layout) {
    const effectiveLayout = isMobileChat() ? "docked" : layout;
    const isModal = effectiveLayout === "modal";
    chatPopup?.classList.toggle("is-modal", isModal);
    chatDialog?.setAttribute("aria-modal", isModal ? "true" : "false");

    if (chatLayoutToggle) {
      chatLayoutToggle.hidden = isMobileChat();
      chatLayoutToggle.setAttribute("aria-pressed", isModal ? "true" : "false");
      chatLayoutToggle.setAttribute(
        "aria-label",
        isModal ? "Switch chat to corner panel" : "Open chat in modal"
      );
      chatLayoutToggle.title = isModal ? "Dock to corner" : "Open in modal";
      // When modal is active, show dock icon (action to dock). When docked, show modal icon.
      chatLayoutToggle.innerHTML = isModal ? LAYOUT_ICON_DOCK : LAYOUT_ICON_MODAL;
    }
  }

  function setChatLayout(layout) {
    if (isMobileChat()) {
      applyChatLayout("docked");
      return;
    }
    const next = layout === "modal" ? "modal" : "docked";
    localStorage.setItem(CHAT_LAYOUT_KEY, next);
    applyChatLayout(next);
  }

  function isMobileChat() {
    return window.matchMedia("(max-width: 600px)").matches;
  }

  applyChatLayout(getChatLayout());

  window.matchMedia("(max-width: 600px)").addEventListener("change", () => {
    applyChatLayout(getChatLayout());
  });

  if (yearEl) {
    yearEl.textContent = new Date().getFullYear();
  }

  // Scroll Spy: Update active nav link based on scroll position
  const navLinks = document.querySelectorAll('.nav-links a[href^="#"]');
  const siteHeader = document.querySelector(".site-header");
  const sectionById = new Map();

  navLinks.forEach((link) => {
    const href = link.getAttribute("href");
    if (!href || !href.startsWith("#")) {
      return;
    }
    const el = document.querySelector(href);
    if (el) {
      sectionById.set(el.id, link);
    }
  });

  function setActiveNavLink(activeId) {
    navLinks.forEach((link) => {
      const href = link.getAttribute("href");
      const isActive = href === `#${activeId}`;
      link.setAttribute("aria-current", isActive ? "page" : "false");
      link.classList.toggle("is-active", isActive);
    });
  }

  if ("IntersectionObserver" in window && sectionById.size > 0) {
    const observed = new Map();
    const spyObserver = new IntersectionObserver(
      (entries) => {
        entries.forEach((entry) => {
          observed.set(entry.target.id, entry);
        });

        let bestId = null;
        let bestRatio = 0;
        observed.forEach((entry, id) => {
          if (entry.isIntersecting && entry.intersectionRatio >= bestRatio) {
            bestRatio = entry.intersectionRatio;
            bestId = id;
          }
        });

        if (bestId) {
          setActiveNavLink(bestId);
        }
      },
      {
        rootMargin: "-72px 0px -55% 0px",
        threshold: [0.1, 0.25, 0.5, 0.75],
      }
    );

    sectionById.forEach((_, id) => {
      const el = document.getElementById(id);
      if (el) {
        spyObserver.observe(el);
      }
    });
  }

  function updateHeaderOnScroll() {
    if (!siteHeader) {
      return;
    }

    siteHeader.classList.toggle("scrolled", window.scrollY > 20);
  }

  let scrollTicking = false;
  function onScroll() {
    if (!scrollTicking) {
      scrollTicking = true;
      requestAnimationFrame(() => {
        updateHeaderOnScroll();
        scrollTicking = false;
      });
    }
  }

  window.addEventListener("scroll", onScroll, { passive: true });
  updateHeaderOnScroll();

  function getInitialTheme() {
    const current = document.documentElement.dataset.theme;
    if (current === "light" || current === "dark") {
      return current;
    }

    const savedTheme = localStorage.getItem("theme");
    if (savedTheme === "light" || savedTheme === "dark") {
      return savedTheme;
    }
    return window.matchMedia("(prefers-color-scheme: light)").matches
      ? "light"
      : "dark";
  }

  function setTheme(theme) {
    document.documentElement.dataset.theme = theme;
    localStorage.setItem("theme", theme);

    const isDark = theme === "dark";
    themeToggleIcon.textContent = isDark ? "☀" : "☾";
    themeToggleLabel.textContent = isDark ? "Light" : "Dark";
    themeToggle.setAttribute(
      "aria-label",
      isDark ? "Switch to light mode" : "Switch to dark mode"
    );
  }

  setTheme(getInitialTheme());

  themeToggle.addEventListener("click", () => {
    setTheme(
      document.documentElement.dataset.theme === "dark" ? "light" : "dark"
    );
  });

  function scrollMessagesToBottom() {
    requestAnimationFrame(() => {
      chatMessages.scrollTop = chatMessages.scrollHeight;
    });
  }

  function syncChatComposeState() {
    if (!chatCompose || !chatDialog) {
      return;
    }
    chatCompose.classList.toggle(
      "is-active",
      !chatDialog.classList.contains("is-initial")
    );
  }

  function setChatActive() {
    chatDialog?.classList.remove("is-initial");
    syncChatComposeState();
  }

  function setChatInitial() {
    chatDialog?.classList.add("is-initial");
    syncChatComposeState();
  }

  function updateMobileChatViewport() {
    if (!chatDialog || !isMobileChat()) {
      chatDialog?.classList.remove("is-keyboard-open");
      chatDialog?.style.removeProperty("--chat-viewport-height");
      return;
    }

    const viewport = window.visualViewport;
    if (!viewport) {
      return;
    }

    const keyboardOpen = viewport.height < window.innerHeight * 0.75;
    if (keyboardOpen) {
      chatDialog.style.setProperty("--chat-viewport-height", `${viewport.height}px`);
      chatDialog.classList.add("is-keyboard-open");
    } else {
      chatDialog.style.removeProperty("--chat-viewport-height");
      chatDialog.classList.remove("is-keyboard-open");
    }
  }

  if (window.visualViewport) {
    window.visualViewport.addEventListener("resize", updateMobileChatViewport);
    window.visualViewport.addEventListener("scroll", updateMobileChatViewport);
  }

  function setLoading(loading) {
    isLoading = loading;
    chatInput.disabled = loading;
    sendButton.disabled = loading;
    clearButton.disabled = loading;
    suggestedButtons.forEach((btn) => {
      btn.disabled = loading;
    });
  }

  function setStatus(message, type) {
    chatStatus.textContent = message || "";
    chatStatus.className = "chat-status";
    if (type) {
      chatStatus.classList.add(`is-${type}`);
    }
  }

  function updateCharCount() {
    const length = chatInput.value.length;
    charCount.textContent = `${length} / ${MAX_LENGTH}`;
    charCount.classList.toggle("is-over", length > MAX_LENGTH);
    charCount.hidden = length < 350 && length <= MAX_LENGTH;
  }

  function escapeHtml(text) {
    return text
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;")
      .replace(/'/g, "&#39;");
  }

  function renderInlineMarkdown(text) {
    return escapeHtml(text)
      .replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, (_, label, href) => {
        const safeHref = href.replace(/"/g, "&quot;");
        const isExternal = /^https?:\/\//i.test(href);
        const relAttrs = isExternal ? ' target="_blank" rel="noopener noreferrer"' : "";
        return `<a href="${safeHref}"${relAttrs}>${label}</a>`;
      })
      .replace(/`([^`]+)`/g, "<code>$1</code>")
      .replace(/\*\*([^*]+)\*\*/g, "<strong>$1</strong>")
      .replace(/\*([^*]+)\*/g, "<em>$1</em>");
  }

  function renderMarkdown(text) {
    const lines = text.replace(/\r\n/g, "\n").split("\n");
    const blocks = [];
    let index = 0;

    while (index < lines.length) {
      const line = lines[index];

      if (/^\d+\.\s+/.test(line)) {
        const items = [];
        while (index < lines.length && /^\d+\.\s+/.test(lines[index])) {
          items.push(lines[index].replace(/^\d+\.\s+/, ""));
          index += 1;
        }
        blocks.push(
          `<ol>${items.map((item) => `<li>${renderInlineMarkdown(item)}</li>`).join("")}</ol>`
        );
        continue;
      }

      if (/^\s*[-*]\s+/.test(line)) {
        const items = [];
        while (index < lines.length && /^\s*[-*]\s+/.test(lines[index])) {
          items.push(lines[index].replace(/^\s*[-*]\s+/, ""));
          index += 1;
        }
        blocks.push(
          `<ul>${items.map((item) => `<li>${renderInlineMarkdown(item)}</li>`).join("")}</ul>`
        );
        continue;
      }

      if (line.trim() === "") {
        index += 1;
        continue;
      }

      const paragraphLines = [];
      while (
        index < lines.length &&
        lines[index].trim() !== "" &&
        !/^\d+\.\s+/.test(lines[index]) &&
        !/^\s*[-*]\s+/.test(lines[index])
      ) {
        paragraphLines.push(lines[index]);
        index += 1;
      }

      blocks.push(`<p>${renderInlineMarkdown(paragraphLines.join(" "))}</p>`);
    }

    return blocks.join("") || `<p>${renderInlineMarkdown(text)}</p>`;
  }

  function setMessageContent(body, text, { markdown = false } = {}) {
    body.classList.toggle("markdown-body", markdown);
    if (markdown) {
      body.innerHTML = renderMarkdown(text);
      return;
    }
    body.textContent = text;
  }

  function appendMessage(role, text, options = {}) {
    const wrapper = document.createElement("div");
    wrapper.className = `message message-${role}`;
    if (options.loading) {
      wrapper.classList.add("message-loading");
    }
    if (options.error) {
      wrapper.classList.add("message-error");
    }
    if (options.streaming) {
      wrapper.classList.add("message-streaming");
    }

    const body = document.createElement("div");
    body.className = "message-body";

    if (role === "error") {
      setMessageContent(body, text, { markdown: true });
      const label = document.createElement("div");
      label.className = "message-label";
      label.textContent = "Error";
      wrapper.append(label, body);
    } else if (options.welcome) {
      wrapper.classList.add("message-welcome");
      const sender = document.createElement("span");
      sender.className = "message-sender";
      sender.textContent = "Assistant";
      const messageText = document.createElement("span");
      messageText.className = "message-text";
      messageText.textContent = text;
      body.append(sender, messageText);
      wrapper.append(body);
    } else {
      const useMarkdown = role === "assistant" && !options.streaming;
      setMessageContent(body, text, { markdown: useMarkdown });
      wrapper.append(body);
    }
    chatMessages.appendChild(wrapper);
    scrollMessagesToBottom();

    return wrapper;
  }

  function createAssistantMessage() {
    const wrapper = appendMessage("assistant", "", { streaming: true });
    const body = wrapper.querySelector(".message-body");
    return { wrapper, body };
  }

  function finishAssistantMessage(wrapper) {
    wrapper.classList.remove("message-streaming");
  }

  function openChat(options = {}) {
    const preferredLayout = options.layout === "modal" || options.layout === "docked"
      ? options.layout
      : getChatLayout();
    applyChatLayout(preferredLayout);

    lastFocusedElement = document.activeElement;
    chatPopup.hidden = false;
    requestAnimationFrame(() => {
      chatPopup.classList.add("is-open");
    });
    document.body.classList.add("chat-open");
    chatInput.focus();
  }

  function closeChat() {
    chatPopup.classList.remove("is-open");
    document.body.classList.remove("chat-open");
    window.setTimeout(() => {
      if (!chatPopup.classList.contains("is-open")) {
        chatPopup.hidden = true;
      }
    }, 200);

    if (lastFocusedElement instanceof HTMLElement) {
      lastFocusedElement.focus();
    }
  }

  openChatButtons.forEach((button) => {
    button.addEventListener("click", () => {
      const layout = button.getAttribute("data-open-chat");
      openChat({
        layout: layout === "modal" || layout === "docked" ? layout : undefined,
      });
    });
  });

  closeChatButton.addEventListener("click", closeChat);
  chatBackdrop.addEventListener("click", () => {
    if (chatPopup.classList.contains("is-modal")) {
      closeChat();
    }
  });

  chatLayoutToggle?.addEventListener("click", () => {
    if (isMobileChat()) {
      return;
    }
    const next = getChatLayout() === "modal" ? "docked" : "modal";
    setChatLayout(next);
    if (!chatPopup.classList.contains("is-open")) {
      openChat({ layout: next });
    }
  });

  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && chatPopup.classList.contains("is-open")) {
      closeChat();
    }
  });

  function parseValidationErrors(payload) {
    if (!payload) {
      return "Invalid request.";
    }

    if (typeof payload === "string") {
      return payload;
    }

    if (payload.error) {
      return payload.error;
    }

    if (payload.title && payload.errors) {
      const messages = Object.values(payload.errors).flat();
      return messages.join(" ") || payload.title;
    }

    if (payload.title) {
      return payload.title;
    }

    return "Invalid request.";
  }

  async function readErrorPayload(response) {
    const contentType = response.headers.get("content-type") || "";
    if (!contentType.includes("application/json")) {
      return null;
    }

    try {
      return await response.json();
    } catch {
      return null;
    }
  }

  async function sendQuestion(question) {
    const trimmed = question.trim();

    if (!trimmed) {
      setStatus("Please enter a question.", "error");
      chatInput.focus();
      return;
    }

    if (trimmed.length > MAX_LENGTH) {
      setStatus(`Question must be ${MAX_LENGTH} characters or fewer.`, "error");
      chatInput.focus();
      return;
    }

    setStatus("");
    appendMessage("user", trimmed);
    setChatActive();
    chatInput.value = "";
    updateCharCount();
    setLoading(true);
    const { wrapper: assistantWrapper, body: assistantBody } = createAssistantMessage();

    try {
      const response = await fetch(API_URL, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          question: trimmed,
          conversationId: conversationId,
        }),
      });

      if (!response.ok) {
        assistantWrapper.remove();
        const payload = await readErrorPayload(response);

        if (response.status === 400) {
          const message = parseValidationErrors(payload);
          appendMessage("error", message, { error: true });
          setStatus(message, "error");
          return;
        }

        if (response.status === 429) {
          const message = withContactDetails(
            "Too many requests. Please wait a moment and try again."
          );
          appendMessage("error", message, { error: true });
          setStatus("Too many requests. Please wait a moment and try again.", "warning");
          return;
        }

        const message = withContactDetails(
          "Something went wrong. Please try again."
        );
        appendMessage("error", message, { error: true });
        setStatus("Something went wrong. Please try again.", "error");
        return;
      }

      const headerConversationId = response.headers.get("X-Conversation-Id");
      if (headerConversationId) {
        conversationId = headerConversationId;
      }

      const reader = response.body?.getReader();
      if (!reader) {
        throw new Error("Streaming is not supported in this browser.");
      }

      const decoder = new TextDecoder();
      let streamedText = "";

      while (true) {
        const { done, value } = await reader.read();
        if (done) {
          break;
        }

        streamedText += decoder.decode(value, { stream: true });
        assistantBody.textContent = streamedText;
        scrollMessagesToBottom();
      }

      streamedText += decoder.decode();
      const finalText = streamedText.trim()
        ? streamedText.trim()
        : withContactDetails("No answer returned. Please try again.");
      setMessageContent(assistantBody, finalText, { markdown: true });
      finishAssistantMessage(assistantWrapper);
    } catch {
      assistantWrapper.remove();
      const message = withContactDetails(
        "Unable to reach the server. Please try again."
      );
      appendMessage("error", message, { error: true });
      setStatus("Unable to reach the server. Please try again.", "error");
    } finally {
      setLoading(false);
      chatInput.focus();
    }
  }

  function showWelcomeMessage() {
    chatMessages.innerHTML = "";
    appendMessage("assistant", WELCOME_MESSAGE, { welcome: true });
    setChatInitial();
  }

  function resetConversation() {
    conversationId = null;
    showWelcomeMessage();
    setStatus("");
    chatInput.value = "";
    updateCharCount();
    chatInput.focus();
  }

  chatForm.addEventListener("submit", (event) => {
    event.preventDefault();
    if (isLoading) {
      return;
    }
    sendQuestion(chatInput.value);
  });

  chatInput.addEventListener("input", updateCharCount);

  chatInput.addEventListener("focus", () => {
    scrollMessagesToBottom();
    updateMobileChatViewport();
  });

  chatInput.addEventListener("keydown", (event) => {
    if (event.key === "Enter" && !event.shiftKey) {
      event.preventDefault();
      if (!isLoading) {
        chatForm.requestSubmit();
      }
    }
  });

  clearButton.addEventListener("click", () => {
    if (isLoading) {
      return;
    }
    resetConversation();
  });

  suggestedButtons.forEach((button) => {
    button.addEventListener("click", () => {
      if (isLoading) {
        return;
      }
      const question = button.getAttribute("data-question");
      if (question) {
        setChatActive();
        sendQuestion(question);
      }
    });
  });

  document.querySelectorAll(".message-assistant:not(.message-welcome) .message-body").forEach((body) => {
    const text = body.textContent.trim();
    if (text) {
      setMessageContent(body, text, { markdown: true });
    }
  });

  updateCharCount();
  syncChatComposeState();
})();