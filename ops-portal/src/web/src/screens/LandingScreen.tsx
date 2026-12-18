import { LandingHeader } from "@/components/LandingHeader";
import { MicrosoftSignIn } from "@/components/MicrosoftSignIn";
import { OrderRoute } from "@/components/OrderRoute";

/** What a visitor who isn't signed in sees (screens spec, Landing page). */
export function LandingScreen() {
  return (
    <div className="flex min-h-screen flex-col dark bg-background text-foreground">
      <LandingHeader />
      <main className="mx-auto grid w-full max-w-6xl flex-1 items-center gap-12 px-6 py-16 md:grid-cols-2">
        <div className="flex flex-col gap-6">
          <h1 className="text-4xl font-semibold tracking-tight md:text-5xl">
            Every delivery order,
            <br />
            followed into the POS.
          </h1>
          <p className="max-w-prose text-muted-foreground text-lg">
            See where each order is, why one didn&apos;t make it, and what to do
            next.
          </p>
          <MicrosoftSignIn />
          <p className="text-muted-foreground text-sm">
            Demo: sign in with any work, school or personal Microsoft account.
            The orders are simulated.
          </p>
        </div>
        <OrderRoute />
      </main>
      <footer className="text-muted-foreground border-t px-6 py-4 text-xs">
        GrabFood is simulated from its public Partner API documentation. This
        project isn&apos;t affiliated with Grab, and the POS is a mock.
      </footer>
    </div>
  );
}
