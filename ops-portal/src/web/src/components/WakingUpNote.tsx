/** Shown once the first load is slower than usual, after a quiet period (screens spec, Waking up). */
export function WakingUpNote() {
  return (
    <p role="status" className="text-muted-foreground text-sm">
      Waking up after a quiet period. This can take up to 90 seconds. The page
      fills in by itself, so there&apos;s no need to refresh.
    </p>
  );
}
