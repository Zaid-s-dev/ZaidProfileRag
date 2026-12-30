(function () {
  const {
    API_URL,
    WARMUP_URL,
    TRANSCRIBE_URL,
    MAX_LENGTH,
    MAX_RECORDING_MS,
    MAX_AUDIO_UPLOAD_BYTES,
    CHAT_LAYOUT_KEY,
    THEME_KEY,
    LAYOUT_ICON_MODAL,
    LAYOUT_ICON_DOCK,
    CONTACT_REACH_OUT,
  } = window.ChatConstants;

  const chatForm = document.getElementById("chat-form");
  const chatInput = document.getElementById("chat-input");
  const chatMessages = document.getElementById("chat-messages");
  const chatStatus = document.getElementById("chat-status");
  const sendButton = document.getElementById("send-button");
  const voiceButton = document.getElementById("voice-button");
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

  let conversationId = null;
  let isLoading = false;
  let lastFocusedElement = null;
  let chatWarmupPromise = null;
  let chatReady = false;

  const SpeechRecognitionCtor = window.SpeechRecognition || window.webkitSpeechRecognition;
  const canUseWebSpeech = typeof SpeechRecognitionCtor === "function";
  const canUseMediaRecorder =
    typeof navigator !== "undefined" &&
    !!navigator.mediaDevices &&
    typeof navigator.mediaDevices.getUserMedia === "function" &&
    typeof MediaRecorder !== "undefined";
  const voiceInputSupported = canUseWebSpeech || canUseMediaRecorder;

  let voiceMode = null;
  let isVoiceBusy = false;
  let recognition = null;
  let mediaRecorder = null;
  let mediaStream = null;
  let recordedChunks = [];
  let recordingTimerId = null;
  let voiceBaseText = "";

  function warmupChatAssistant() {
    if (chatReady) {
      return Promise.resolve();
    }

    if (chatWarmupPromise) {
      return chatWarmupPromise;
    }

    chatWarmupPromise = fetch(WARMUP_URL, {
      method: "POST",
      cache: "no-store",
      headers: { Accept: "application/json" },
    })
      .then((response) => {
        if (response.ok) {
          chatReady = true;
          return;
        }

        chatWarmupPromise = null;
      })
      .catch(() => {
        chatWarmupPromise = null;
      });

    return chatWarmupPromise;
  }

  async function ensureChatWarmedUp() {
    if (chatReady) {
      return;
    }

    setStatus("Starting assistant…");
    await warmupChatAssistant();
    if (chatReady) {
      setStatus("");
    }
  }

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

  const header = document.querySelector(".site-header");
  const menuButton = document.querySelector(".menu-toggle");
  const nav = document.getElementById("navigation");
  const links = Array.from(nav.querySelectorAll("a"));
  const sections = links.map(link => document.querySelector(link.hash));

  function setMenu(open) {
    header.classList.toggle("menu-open", open);
    menuButton.setAttribute("aria-expanded", String(open));
  }

  menuButton.addEventListener("click", () => {
    const open = !header.classList.contains("menu-open");
    setMenu(open);
    if (open) links[0].focus({ preventScroll: true });
  });
  document.addEventListener("click", event => {
    if (!menuButton.contains(event.target)) setMenu(false);
  });
  document.addEventListener("focusin", event => {
    if (!header.contains(event.target)) setMenu(false);
  });
  document.addEventListener("keydown", event => {
    if (event.key === "Escape" && header.classList.contains("menu-open")) {
      setMenu(false);
      menuButton.focus();
    }
  });

  let currentSection;
  let scrollFrame;
  function updateNavigation() {
    scrollFrame = null;
    const threshold = header.offsetHeight + 60;
    const index = sections.findLastIndex(section => section.getBoundingClientRect().top <= threshold);
    if (index === currentSection) return;
    currentSection = index;
    links.forEach((link, i) => {
      if (i === index) link.setAttribute("aria-current", "location");
      else link.removeAttribute("aria-current");
    });
  }
  window.addEventListener("scroll", () => {
    if (!scrollFrame) scrollFrame = requestAnimationFrame(updateNavigation);
  }, { passive: true });
  window.addEventListener("resize", updateNavigation);
  updateNavigation();

  function revealLinkedEmployer() {
    const employer = document.querySelector(".timeline-item:target details");
    if (employer) employer.open = true;
  }
  window.addEventListener("hashchange", revealLinkedEmployer);
  revealLinkedEmployer();

  const skillsToggle = document.getElementById("skills-toggle");
  const skillGroups = document.getElementById("skill-groups");
  function setSkillsExpanded(expanded) {
    skillGroups.classList.toggle("is-compact", !expanded);
    skillsToggle.setAttribute("aria-expanded", String(expanded));
    skillsToggle.querySelector("span").textContent = expanded ? "Show fewer skills" : "Show all skills";
  }
  setSkillsExpanded(false);
  skillsToggle.hidden = false;
  skillsToggle.addEventListener("click", () => {
    setSkillsExpanded(skillsToggle.getAttribute("aria-expanded") !== "true");
  });

  const localTime = document.getElementById("local-time");
  const clock = new Intl.DateTimeFormat("en-US", {
    timeZone: "Asia/Karachi", hour: "numeric", minute: "2-digit"
  });
  function showLocalTime() {
    const now = new Date();
    localTime.dateTime = now.toISOString();
    localTime.textContent = clock.format(now);
  }
  showLocalTime();
  setInterval(showLocalTime, 15000);

  function getInitialTheme() {
    const current = document.documentElement.dataset.theme;
    if (current === "light" || current === "dark") {
      return current;
    }

    const savedTheme = localStorage.getItem(THEME_KEY);
    if (savedTheme === "light" || savedTheme === "dark") {
      return savedTheme;
    }
    return window.matchMedia("(prefers-color-scheme: light)").matches
      ? "light"
      : "dark";
  }

  function setTheme(theme) {
    document.documentElement.dataset.theme = theme;
    localStorage.setItem(THEME_KEY, theme);

    const isDark = theme === "dark";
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
    if (voiceButton) {
      voiceButton.disabled = loading || isVoiceBusy;
    }
    suggestedButtons.forEach((btn) => {
      btn.disabled = loading;
    });
  }

  function setVoiceListeningUi(listening) {
    if (!voiceButton) {
      return;
    }

    voiceButton.classList.toggle("is-listening", listening);
    voiceButton.setAttribute("aria-pressed", listening ? "true" : "false");
    voiceButton.setAttribute(
      "aria-label",
      listening ? "Stop listening" : "Speak your question"
    );
    voiceButton.title = listening ? "Stop listening" : "Speak your question";
  }

  function clearRecordingTimer() {
    if (recordingTimerId !== null) {
      window.clearTimeout(recordingTimerId);
      recordingTimerId = null;
    }
  }

  function stopMediaTracks() {
    if (!mediaStream) {
      return;
    }

    mediaStream.getTracks().forEach((track) => track.stop());
    mediaStream = null;
  }

  function applyTranscript(text) {
    const cleaned = String(text || "")
      .replace(/\s+/g, " ")
      .trim()
      .slice(0, MAX_LENGTH);
    chatInput.value = cleaned;
    updateCharCount();
    chatInput.focus();
    return cleaned;
  }

  async function transcribeBlob(blob) {
    if (!blob || blob.size < 1024) {
      throw new Error("Audio clip is too short.");
    }

    if (blob.size > MAX_AUDIO_UPLOAD_BYTES) {
      throw new Error("Audio clip is too large.");
    }

    const formData = new FormData();
    const extension = (blob.type || "").includes("ogg")
      ? "ogg"
      : (blob.type || "").includes("mp4") || (blob.type || "").includes("m4a")
        ? "m4a"
        : (blob.type || "").includes("wav")
          ? "wav"
          : (blob.type || "").includes("mpeg") || (blob.type || "").includes("mp3")
            ? "mp3"
            : "webm";
    formData.append("audio", blob, `recording.${extension}`);

    const response = await fetch(TRANSCRIBE_URL, {
      method: "POST",
      body: formData,
    });

    if (response.status === 429) {
      throw new Error("Too many voice requests. Please wait a moment.");
    }

    if (!response.ok) {
      const payload = await readErrorPayload(response);
      throw new Error(
        (payload && (payload.error || payload.title)) ||
          "Could not transcribe that audio."
      );
    }

    const payload = await response.json();
    if (!payload || !payload.text) {
      throw new Error("Could not understand that audio. Try again.");
    }

    return payload.text;
  }

  async function finishMediaRecording(blob) {
    isVoiceBusy = true;
    setLoading(isLoading);
    setStatus("Transcribing…");

    try {
      const text = await transcribeBlob(blob);
      const merged = [voiceBaseText, text].filter(Boolean).join(" ");
      applyTranscript(merged);
      setStatus("");
    } catch (error) {
      setStatus(
        error instanceof Error ? error.message : "Could not transcribe that audio.",
        "error"
      );
    } finally {
      isVoiceBusy = false;
      setVoiceListeningUi(false);
      setLoading(isLoading);
    }
  }

  function pickRecorderMimeType() {
    const candidates = [
      "audio/webm;codecs=opus",
      "audio/webm",
      "audio/ogg;codecs=opus",
      "audio/mp4",
    ];
    for (const type of candidates) {
      if (MediaRecorder.isTypeSupported?.(type)) {
        return type;
      }
    }
    return "";
  }

  async function startMediaRecorderCapture() {
    if (!canUseMediaRecorder) {
      setStatus("Voice input is not supported in this browser.", "error");
      return;
    }

    if (!window.isSecureContext) {
      setStatus("Voice input needs a secure (HTTPS) connection.", "error");
      return;
    }

    recordedChunks = [];
    voiceBaseText = chatInput.value.trim();
    const mimeType = pickRecorderMimeType();

    try {
      mediaStream = await navigator.mediaDevices.getUserMedia({ audio: true });
    } catch {
      setStatus("Microphone permission denied.", "error");
      setVoiceListeningUi(false);
      return;
    }

    try {
      mediaRecorder = mimeType
        ? new MediaRecorder(mediaStream, { mimeType })
        : new MediaRecorder(mediaStream);
    } catch {
      stopMediaTracks();
      setStatus("Could not start audio recording.", "error");
      setVoiceListeningUi(false);
      return;
    }

    voiceMode = "recorder";
    setVoiceListeningUi(true);
    setStatus("Listening… tap the mic again when done.");

    mediaRecorder.addEventListener("dataavailable", (event) => {
      if (event.data && event.data.size > 0) {
        recordedChunks.push(event.data);
      }
    });

    mediaRecorder.addEventListener("stop", () => {
      clearRecordingTimer();
      stopMediaTracks();
      const type = mediaRecorder?.mimeType || mimeType || "audio/webm";
      mediaRecorder = null;
      voiceMode = null;
      const blob = new Blob(recordedChunks, { type });
      recordedChunks = [];
      void finishMediaRecording(blob);
    });

    mediaRecorder.start(250);
    recordingTimerId = window.setTimeout(() => {
      stopVoiceCapture();
    }, MAX_RECORDING_MS);
  }

  function stopMediaRecorderCapture() {
    if (!mediaRecorder || mediaRecorder.state === "inactive") {
      stopMediaTracks();
      clearRecordingTimer();
      voiceMode = null;
      setVoiceListeningUi(false);
      return;
    }

    try {
      mediaRecorder.stop();
    } catch {
      stopMediaTracks();
      clearRecordingTimer();
      voiceMode = null;
      setVoiceListeningUi(false);
    }
  }

  function startWebSpeechCapture() {
    if (!canUseWebSpeech) {
      void startMediaRecorderCapture();
      return;
    }

    if (!window.isSecureContext) {
      setStatus("Voice input needs a secure (HTTPS) connection.", "error");
      return;
    }

    recognition = new SpeechRecognitionCtor();
    recognition.continuous = true;
    recognition.interimResults = true;
    recognition.lang = document.documentElement.lang || "en-US";

    let finalTranscript = "";
    let sawResult = false;
    voiceBaseText = chatInput.value.trim();
    voiceMode = "speech";
    setVoiceListeningUi(true);
    setStatus("Listening… tap the mic again when done.");

    recognition.onresult = (event) => {
      let interim = "";
      for (let i = event.resultIndex; i < event.results.length; i += 1) {
        const result = event.results[i];
        const piece = result[0]?.transcript || "";
        if (result.isFinal) {
          finalTranscript = `${finalTranscript} ${piece}`.trim();
          sawResult = true;
        } else {
          interim += piece;
        }
      }

      const combined = `${voiceBaseText} ${finalTranscript} ${interim}`.replace(/\s+/g, " ").trim();
      chatInput.value = combined.slice(0, MAX_LENGTH);
      updateCharCount();
    };

    recognition.onerror = (event) => {
      const error = event.error || "";
      recognition = null;
      clearRecordingTimer();
      voiceMode = null;
      setVoiceListeningUi(false);

      if (error === "not-allowed" || error === "service-not-allowed") {
        setStatus("Microphone permission denied.", "error");
        return;
      }

      if (error === "aborted") {
        return;
      }

      if (!sawResult && canUseMediaRecorder) {
        setStatus("Switching to backup voice mode…");
        void startMediaRecorderCapture();
        return;
      }

      if (!sawResult) {
        setStatus("Could not hear that. Try again or type your question.", "error");
      }
    };

    recognition.onend = () => {
      const wasActive = voiceMode === "speech";
      recognition = null;
      clearRecordingTimer();
      voiceMode = null;
      setVoiceListeningUi(false);

      if (!wasActive) {
        return;
      }

      const text = `${voiceBaseText} ${finalTranscript}`.replace(/\s+/g, " ").trim();
      if (text) {
        applyTranscript(text);
        setStatus("");
        return;
      }

      if (!sawResult && canUseMediaRecorder) {
        setStatus("Switching to backup voice mode…");
        void startMediaRecorderCapture();
        return;
      }

      setStatus("Could not hear that. Try again or type your question.", "error");
    };

    try {
      recognition.start();
    } catch {
      recognition = null;
      voiceMode = null;
      setVoiceListeningUi(false);
      if (canUseMediaRecorder) {
        void startMediaRecorderCapture();
      } else {
        setStatus("Could not start voice input.", "error");
      }
      return;
    }

    recordingTimerId = window.setTimeout(() => {
      stopVoiceCapture();
    }, MAX_RECORDING_MS);
  }

  function stopWebSpeechCapture() {
    clearRecordingTimer();
    if (!recognition) {
      voiceMode = null;
      setVoiceListeningUi(false);
      return;
    }

    try {
      recognition.stop();
    } catch {
      recognition = null;
      voiceMode = null;
      setVoiceListeningUi(false);
    }
  }

  function stopVoiceCapture() {
    if (voiceMode === "speech") {
      stopWebSpeechCapture();
      return;
    }

    if (voiceMode === "recorder") {
      stopMediaRecorderCapture();
    }
  }

  function startVoiceCapture() {
    if (isLoading || isVoiceBusy || voiceMode) {
      return;
    }

    setStatus("");
    if (canUseWebSpeech) {
      startWebSpeechCapture();
      return;
    }

    void startMediaRecorderCapture();
  }

  function toggleVoiceCapture() {
    if (voiceMode) {
      stopVoiceCapture();
      return;
    }

    startVoiceCapture();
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
        // href is already HTML-escaped; only allow safe URL schemes.
        if (!/^(https?:\/\/|mailto:|tel:|#|\/)/i.test(href)) {
          return label;
        }
        const isExternal = /^https?:\/\//i.test(href);
        const relAttrs = isExternal ? ' target="_blank" rel="noopener noreferrer"' : "";
        return `<a href="${href}"${relAttrs}>${label}</a>`;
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
    warmupChatAssistant();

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
    stopVoiceCapture();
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
      if (voiceMode) {
        event.preventDefault();
        stopVoiceCapture();
        return;
      }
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
    stopVoiceCapture();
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
      await ensureChatWarmedUp();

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
    stopVoiceCapture();
    resetConversation();
  });

  if (voiceButton) {
    if (voiceInputSupported) {
      voiceButton.hidden = false;
      voiceButton.addEventListener("click", () => {
        if (isLoading || isVoiceBusy) {
          return;
        }
        toggleVoiceCapture();
      });
    } else {
      voiceButton.hidden = true;
    }
  }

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
  warmupChatAssistant();
  initCertificateCarousel();
  initProjectLightbox();
})();

function initCertificateCarousel() {
  const gallery = document.getElementById("cert-gallery");
  const prevBtn = document.getElementById("cert-carousel-prev");
  const nextBtn = document.getElementById("cert-carousel-next");
  const status = document.getElementById("cert-carousel-status");
  const dotsContainer = document.getElementById("cert-carousel-dots");
  const slides = gallery ? Array.from(gallery.querySelectorAll(".cert-shot")) : [];

  if (!gallery || !prevBtn || !nextBtn || !status || !dotsContainer || slides.length === 0) {
    return;
  }

  let currentIndex = 0;
  let scrollFrame = 0;
  const prefersReducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  const dots = slides.map((slide, index) => {
    const dot = document.createElement("button");
    dot.type = "button";
    dot.className = "cert-carousel-dot";
    dot.setAttribute("aria-label", `Show certificate ${index + 1}: ${slide.querySelector("figcaption")?.textContent?.trim() || ""}`);
    dot.addEventListener("click", () => showSlide(index));
    dotsContainer.appendChild(dot);
    return dot;
  });

  function slidePosition(index) {
    return slides[index].offsetLeft - slides[0].offsetLeft;
  }

  function updateState(index) {
    currentIndex = (index + slides.length) % slides.length;
    status.textContent = `Certificate ${currentIndex + 1} of ${slides.length}`;
    dots.forEach((dot, dotIndex) => {
      dot.setAttribute("aria-current", dotIndex === currentIndex ? "true" : "false");
    });
  }

  function showSlide(index) {
    const nextIndex = (index + slides.length) % slides.length;
    gallery.scrollTo({
      left: slidePosition(nextIndex),
      behavior: prefersReducedMotion ? "auto" : "smooth",
    });
    updateState(nextIndex);
  }

  gallery.addEventListener("scroll", () => {
    if (scrollFrame) {
      cancelAnimationFrame(scrollFrame);
    }
    scrollFrame = requestAnimationFrame(() => {
      const nearestIndex = slides.reduce((nearest, slide, index) => {
        const nearestDistance = Math.abs(gallery.scrollLeft - slidePosition(nearest));
        const distance = Math.abs(gallery.scrollLeft - slidePosition(index));
        return distance < nearestDistance ? index : nearest;
      }, 0);
      updateState(nearestIndex);
    });
  }, { passive: true });

  gallery.addEventListener("keydown", (event) => {
    if (event.key === "ArrowLeft") {
      event.preventDefault();
      showSlide(currentIndex - 1);
    } else if (event.key === "ArrowRight") {
      event.preventDefault();
      showSlide(currentIndex + 1);
    }
  });

  prevBtn.addEventListener("click", () => showSlide(currentIndex - 1));
  nextBtn.addEventListener("click", () => showSlide(currentIndex + 1));
  window.addEventListener("resize", () => showSlide(currentIndex));

  updateState(0);
}

function initProjectLightbox() {
  const dialog = document.getElementById("project-lightbox");
  const img = document.getElementById("project-lightbox-img");
  const caption = document.getElementById("project-lightbox-caption");
  const closeBtn = document.getElementById("project-lightbox-close");
  const prevBtn = document.getElementById("project-lightbox-prev");
  const nextBtn = document.getElementById("project-lightbox-next");
  const galleries = document.querySelectorAll(".project-gallery");

  if (!dialog || !img || !caption || galleries.length === 0) {
    return;
  }

  /** @type {HTMLAnchorElement[]} */
  let items = [];
  let index = 0;
  let lastTrigger = null;

  function getLinks(gallery) {
    return Array.from(gallery.querySelectorAll(":scope > .project-shot > a[href], :scope > figure > a[href]"))
      .filter((link) => {
        const href = link.getAttribute("href") || "";
        return /\.(png|jpe?g|webp|gif)(\?|$)/i.test(href);
      });
  }

  function showAt(nextIndex) {
    if (!items.length) {
      return;
    }

    index = (nextIndex + items.length) % items.length;
    const link = items[index];
    const thumb = link.querySelector("img");
    const figcaption = link.closest("figure")?.querySelector("figcaption");

    img.src = link.href;
    img.alt = thumb?.alt || figcaption?.textContent?.trim() || "Certificate or project screenshot";
    caption.textContent = (index + 1) + " / " + items.length + "  ·  " + (figcaption?.textContent?.trim() || "");

    const multi = items.length > 1;
    if (prevBtn) {
      prevBtn.hidden = !multi;
      prevBtn.disabled = !multi;
    }
    if (nextBtn) {
      nextBtn.hidden = !multi;
      nextBtn.disabled = !multi;
    }
  }

  function openFrom(link) {
    const gallery = link.closest(".project-gallery");
    if (!gallery) {
      return;
    }

    items = getLinks(gallery);
    index = Math.max(0, items.indexOf(link));
    if (index < 0 || !items.length) {
      return;
    }
    lastTrigger = link;
    showAt(index);

    if (typeof dialog.showModal === "function") {
      dialog.showModal();
    } else {
      dialog.setAttribute("open", "");
    }
  }

  function closeLightbox() {
    if (typeof dialog.close === "function") {
      dialog.close();
    } else {
      dialog.removeAttribute("open");
    }
  }

  galleries.forEach((gallery) => {
    gallery.addEventListener("click", (event) => {
      const link = event.target.closest("a[href]");
      if (!link || !gallery.contains(link)) {
        return;
      }
      const href = link.getAttribute("href") || "";
      if (!/\.(png|jpe?g|webp|gif)(\?|$)/i.test(href)) {
        return;
      }
      event.preventDefault();
      openFrom(link);
    });
  });

  closeBtn?.addEventListener("click", () => closeLightbox());
  prevBtn?.addEventListener("click", () => showAt(index - 1));
  nextBtn?.addEventListener("click", () => showAt(index + 1));

  dialog.addEventListener("click", (event) => {
    if (event.target === dialog) {
      closeLightbox();
    }
  });

  dialog.addEventListener("keydown", (event) => {
    if (!dialog.open) {
      return;
    }
    if (event.key === "ArrowLeft") {
      event.preventDefault();
      showAt(index - 1);
    } else if (event.key === "ArrowRight") {
      event.preventDefault();
      showAt(index + 1);
    }
  });

  dialog.addEventListener("close", () => {
    img.removeAttribute("src");
    caption.textContent = "";
    if (lastTrigger && typeof lastTrigger.focus === "function") {
      lastTrigger.focus();
    }
    lastTrigger = null;
    items = [];
  });
}