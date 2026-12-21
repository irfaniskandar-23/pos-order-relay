import { useMe } from "@/hooks/useMe";
import { AssistantScreen } from "@/screens/AssistantScreen";
import { LandingScreen } from "@/screens/LandingScreen";
import { NoAccessScreen } from "@/screens/NoAccessScreen";
import { NotReachedScreen } from "@/screens/NotReachedScreen";
import { OrdersScreen } from "@/screens/OrdersScreen";

/** Asks `/api/me` who is signed in, then picks the screen (screens spec, Which screen shows). */
function App() {
  const me = useMe();

  if (me.loading) {
    return null;
  }
  if (me.status === 401) {
    return <LandingScreen />;
  }
  if (me.status === 403) {
    return <NoAccessScreen />;
  }
  if (me.data === undefined) {
    return <NotReachedScreen onTryAgain={me.refresh} />;
  }
  if (new URLSearchParams(window.location.search).get("view") === "assistant") {
    return (
      <AssistantScreen
        userId={me.data.userId}
        name={me.data.name}
        role={me.data.role}
      />
    );
  }
  return (
    <OrdersScreen
      userId={me.data.userId}
      name={me.data.name}
      role={me.data.role}
    />
  );
}

export default App;
