import { useEffect, useState } from "react";

const usualLoad = 3000;

/** True once a load has taken longer than usual, 3 seconds (screens spec, Waking up; PRD NFR-2). */
export function useSlowLoad(loading: boolean) {
  const [slow, setSlow] = useState(false);

  useEffect(
    function watchTheLoad() {
      if (!loading) {
        return;
      }
      const timer = window.setTimeout(() => setSlow(true), usualLoad);
      return function stopWatching() {
        window.clearTimeout(timer);
        setSlow(false);
      };
    },
    [loading],
  );

  return loading && slow;
}
