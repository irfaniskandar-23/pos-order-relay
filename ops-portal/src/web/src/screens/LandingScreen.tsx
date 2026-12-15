import { Button } from "@/components/ui/button";

const signInAddress = "/.auth/login/aad?post_login_redirect_uri=/";

/** What a visitor who isn't signed in sees. The full design comes later (screens spec, Landing page). */
export function LandingScreen() {
  return (
    <main className="mx-auto flex max-w-xl flex-col gap-4 p-8">
      <h1 className="text-3xl font-semibold">
        Every delivery order, followed into the POS.
      </h1>
      <p className="text-muted-foreground">
        See where each order is, why one didn&apos;t make it, and what to do
        next.
      </p>
      <Button asChild className="self-start">
        <a href={signInAddress}>Sign in with Microsoft</a>
      </Button>
    </main>
  );
}
