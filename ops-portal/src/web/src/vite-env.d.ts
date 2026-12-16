interface ImportMetaEnv {
  /** The deployed commit's short hash, set by the deploy workflow; missing on a laptop. */
  readonly VITE_APP_VERSION?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
