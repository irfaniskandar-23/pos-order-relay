import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { ErrorBoundary } from "react-error-boundary";
import { ThemeProvider } from "next-themes";
import "./index.css";
import App from "./App.tsx";
import { AssistantScreen } from "@/screens/AssistantScreen";
import { CrashScreen } from "@/components/CrashScreen";

const rootElement = document.getElementById("root");
if (rootElement === null) {
  throw new Error("index.html has no element with the id 'root'.");
}

// public/mode.js sets the mode before the first paint, so next-themes' own script is marked as data.
const themeScriptProps = { type: "application/json" };

const root = createRoot(rootElement);
let screen = <App />;
if (import.meta.env.DEV && location.pathname === "/assistant-preview") {
  screen = (
    <AssistantScreen
      userId="local-preview"
      name="Local preview"
      role="Reviewer"
      preview
    />
  );
}
root.render(
  <StrictMode>
    <ThemeProvider
      attribute="class"
      defaultTheme="light"
      enableSystem={false}
      disableTransitionOnChange
      scriptProps={themeScriptProps}
    >
      <ErrorBoundary fallback={<CrashScreen />}>{screen}</ErrorBoundary>
    </ThemeProvider>
  </StrictMode>,
);
