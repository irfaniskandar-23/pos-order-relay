import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { ErrorBoundary } from "react-error-boundary";
import { ThemeProvider } from "next-themes";
import "./index.css";
import App from "./App.tsx";
import { CrashScreen } from "@/components/CrashScreen";

const rootElement = document.getElementById("root");
if (rootElement === null) {
  throw new Error("index.html has no element with the id 'root'.");
}

// public/mode.js sets the mode before the first paint, so next-themes' own script is marked as data.
const themeScriptProps = { type: "application/json" };

const root = createRoot(rootElement);
root.render(
  <StrictMode>
    <ThemeProvider
      attribute="class"
      defaultTheme="light"
      enableSystem={false}
      disableTransitionOnChange
      scriptProps={themeScriptProps}
    >
      <ErrorBoundary fallback={<CrashScreen />}>
        <App />
      </ErrorBoundary>
    </ThemeProvider>
  </StrictMode>,
);
