import { Lock } from "lucide-react";
import { useTheme } from "next-themes";
import { Header } from "@/components/Header";
import { ModeMenu } from "@/components/ModeMenu";
import { Button } from "@/components/ui/button";

const signOutAddress = "/.auth/logout?post_logout_redirect_uri=%2F";

/** Signed in, but not allowed in (screens spec, No access). */
export function NoAccessScreen() {
  const { theme, resolvedTheme, setTheme } = useTheme();

  return (
    <div className="min-h-screen">
      <Header
        modeMenu={
          <ModeMenu mode={theme} showing={resolvedTheme} onPick={setTheme} />
        }
        account={null}
      />
      <main className="mx-auto flex max-w-xl flex-col items-start gap-4 p-8 pt-16">
        <Lock className="text-muted-foreground size-10" aria-hidden="true" />
        <h1 className="text-2xl font-semibold">
          This account doesn&apos;t have access
        </h1>
        <p className="text-muted-foreground">
          You&apos;re signed in, but only approved accounts can open the portal
          right now. If you used the wrong account, sign out and sign in with
          another one. If you need access, ask the portal&apos;s owner.
        </p>
        <Button asChild variant="outline">
          <a href={signOutAddress}>Sign out</a>
        </Button>
      </main>
    </div>
  );
}
