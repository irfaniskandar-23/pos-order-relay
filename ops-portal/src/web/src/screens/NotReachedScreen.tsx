import { Button } from "@/components/ui/button";

export type NotReachedScreenProps = {
  onTryAgain: () => void;
};

/** `/api/me` gave no usable answer. Not designed yet, so it stays plain. */
export function NotReachedScreen({ onTryAgain }: NotReachedScreenProps) {
  return (
    <main className="mx-auto flex max-w-xl flex-col gap-4 p-8">
      <h1 className="text-2xl font-semibold">
        We couldn&apos;t reach the portal
      </h1>
      <p className="text-muted-foreground">
        Check your internet connection, then try again.
      </p>
      <Button className="self-start" onClick={onTryAgain}>
        Try again
      </Button>
    </main>
  );
}
