import { useEffect, useEffectEvent, useState } from "react";

/** What one call to the API answered, in openapi-fetch's shape. */
export type ApiReply<T> = {
  data?: T;
  error?: unknown;
  response: Response;
};

/** One call to the API. It must stay the same function between draws, or it's sent again. */
export type ApiCall<T> = (signal: AbortSignal) => Promise<ApiReply<T>>;

/** A call's state; `status` is missing when no answer came back (ADR-0028 §4). */
export type ApiResult<T> = {
  data: T | undefined;
  status: number | undefined;
  timedOut: boolean;
  problem: unknown;
};

export type ApiState<T> = ApiResult<T> & {
  loading: boolean;
  refresh: () => void;
};

type Answer<T> = ApiResult<T> & {
  call: ApiCall<T> | undefined;
  attempt: number;
};

const twoMinutes = 2 * 60 * 1000;

/** Sends a call once after the first draw, and again only when it changes or on refresh; no call, nothing sent (ADR-0028 §4). */
export function useApi<T>(
  call: ApiCall<T> | undefined,
  onSettled?: (result: ApiResult<T>) => void,
): ApiState<T> {
  const [attempt, setAttempt] = useState(0);
  const [answer, setAnswer] = useState<Answer<T>>();
  const notify = useEffectEvent(function notify(result: ApiResult<T>) {
    onSettled?.(result);
  });

  useEffect(
    function sendCall() {
      if (call === undefined) {
        return;
      }
      const sending = call;
      const cancel = new AbortController();
      const giveUp = AbortSignal.timeout(twoMinutes);
      const signal = AbortSignal.any([cancel.signal, giveUp]);

      function receive(result: ApiResult<T>) {
        if (cancel.signal.aborted) return;
        setAnswer({ call, attempt, ...result });
        notify(result);
      }

      async function send() {
        let result: ApiResult<T>;
        try {
          const reply = await sending(signal);
          const status = reply.response.status;
          result = {
            data: reply.data,
            status,
            timedOut: false,
            problem: reply.error,
          };
        } catch {
          result = {
            data: undefined,
            status: undefined,
            timedOut: giveUp.aborted,
            problem: undefined,
          };
        }
        receive(result);
      }

      void send();
      return () => cancel.abort();
    },
    [call, attempt],
  );

  function refresh() {
    setAttempt(attempt + 1);
  }

  if (call === undefined) {
    return {
      loading: false,
      data: undefined,
      status: undefined,
      timedOut: false,
      problem: undefined,
      refresh,
    };
  }
  const answered =
    answer !== undefined && answer.call === call && answer.attempt === attempt;
  if (!answered) {
    return {
      loading: true,
      data: undefined,
      status: undefined,
      timedOut: false,
      problem: undefined,
      refresh,
    };
  }
  return {
    loading: false,
    data: answer.data,
    status: answer.status,
    timedOut: answer.timedOut,
    problem: answer.problem,
    refresh,
  };
}
