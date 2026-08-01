window.ChatConstants = Object.freeze({
  API_URL: "/api/about/ask",
  WARMUP_URL: "/api/about/warmup",
  TRANSCRIBE_URL: "/api/about/transcribe",
  MAX_LENGTH: 500,
  MAX_RECORDING_MS: 30000,
  MAX_AUDIO_UPLOAD_BYTES: 1 * 1024 * 1024,
  CHAT_LAYOUT_KEY: "chat-layout",
  THEME_KEY: "theme",
  LAYOUT_ICON_MODAL:
    '<svg class="chat-layout-icon" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true" focusable="false"><path fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" d="M9 4H4v5M15 4h5v5M9 20H4v-5M15 20h5v-5"/><path fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" d="M4 4l5 5M20 4l-5 5M4 20l5-5M20 20l-5-5"/></svg>',
  LAYOUT_ICON_DOCK:
    '<svg class="chat-layout-icon" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true" focusable="false"><rect x="3" y="4" width="18" height="16" rx="2" fill="none" stroke="currentColor" stroke-width="1.75"/><rect x="12" y="12" width="7" height="6" rx="1" fill="none" stroke="currentColor" stroke-width="1.75"/></svg>',
  CONTACT_REACH_OUT:
    "Want to reach Zaid directly? " +
    "[Email](mailto:zaid.s.dev@gmail.com) · " +
    "[WhatsApp](https://wa.me/923352995065) · " +
    "[Phone](tel:+923352995065) · " +
    "[LinkedIn](https://linkedin.com/in/zaid-s-dev)",
});
