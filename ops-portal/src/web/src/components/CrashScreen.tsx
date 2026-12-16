import { Bug } from "lucide-react";
import { Button } from "@/components/ui/button";

/** The page crashed while drawing; only a reload can bring it back (screens spec, Errors). */
export function CrashScreen() {
  function reload() {
    window.location.reload();
  }

  return (
    <main className="mx-auto flex max-w-xl flex-col items-start gap-3 p-8 pt-16">
      <div role="alert" className="flex flex-col items-start gap-3">
        <Bug className="text-muted-foreground size-10" aria-hidden="true" />
        <h1 className="text-2xl font-semibold">This page stopped working</h1>
        <p className="text-muted-foreground">
          Something went wrong in the page itself. Reload the page to try again.
          If it keeps happening, tell engineering what you were doing when it
          stopped.
        </p>
        <Button onClick={reload}>Reload page</Button>
      </div>
    </main>
  );
}
