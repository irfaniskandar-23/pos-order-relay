import { Button } from "@/components/ui/button";

const signOutAddress = "/.auth/logout?post_logout_redirect_uri=%2F";

/** Signed in, but not allowed in (screens spec, No access). */
export function NoAccessScreen() {
  return (
    <main className="mx-auto flex max-w-xl flex-col gap-4 p-8">
      <h1 className="text-2xl font-semibold">
        This account doesn&apos;t have access
      </h1>
      <p className="text-muted-foreground">
        You&apos;re signed in, but only approved accounts can open the portal
        right now. If you used the wrong account, sign out and sign in with
        another one. If you need access, ask the portal&apos;s owner.
      </p>
      <Button asChild variant="outline" className="self-start">
        <a href={signOutAddress}>Sign out</a>
      </Button>
    </main>
  );
}
