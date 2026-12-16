import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { ErrorBoundary } from "react-error-boundary";
import "./index.css";
import App from "./App.tsx";
import { CrashScreen } from "@/components/CrashScreen";

const rootElement = document.getElementById("root");
if (rootElement === null) {
  throw new Error("index.html has no element with the id 'root'.");
}

const root = createRoot(rootElement);
root.render(
  <StrictMode>
    <ErrorBoundary fallback={<CrashScreen />}>
      <App />
    </ErrorBoundary>
  </StrictMode>,
);
