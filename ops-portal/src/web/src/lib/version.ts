/** The deployed commit's short hash, or "Local build" (ADR-0028 §2). */
export function appVersion() {
  const deployedCommit = import.meta.env.VITE_APP_VERSION;
  if (deployedCommit === undefined) {
    return "Local build";
  }
  return `Version ${deployedCommit}`;
}
