import { useEffect, useState } from "react";

/** What one call to the API answered, in openapi-fetch's shape. */
export type ApiReply<T> = {
  data?: T;
  error?: unknown;
  response: Response;
};

/** One call to the API. It must stay the same function between draws, or it's sent again. */
export type ApiCall<T> = (signal: AbortSignal) => Promise<ApiReply<T>>;

/** A call's state; `status` is missing when no answer came back (ADR-0028 §4). */
export type ApiState<T> = {
  loading: boolean;
  data: T | undefined;
  status: number | undefined;
  timedOut: boolean;
  problem: unknown;
  refresh: () => void;
};

type Answer<T> = {
  call: ApiCall<T> | undefined;
  attempt: number;
  data: T | undefined;
  status: number | undefined;
  timedOut: boolean;
  problem: unknown;
};

const twoMinutes = 2 * 60 * 1000;

/** Sends a call once after the first draw, and again only when it changes or on refresh; no call, nothing sent (ADR-0028 §4). */
export function useApi<T>(call: ApiCall<T> | undefined): ApiState<T> {
  const [attempt, setAttempt] = useState(0);
  const [answer, setAnswer] = useState<Answer<T>>();

  useEffect(
    function sendCall() {
      if (call === undefined) {
        return;
      }
      const sending = call;
      const cancel = new AbortController();
      const giveUp = AbortSignal.timeout(twoMinutes);
      const signal = AbortSignal.any([cancel.signal, giveUp]);

      async function send() {
        try {
          const reply = await sending(signal);
          const status = reply.response.status;
          setAnswer({
            call,
            attempt,
            data: reply.data,
            status,
            timedOut: false,
            problem: reply.error,
          });
        } catch {
          if (cancel.signal.aborted) {
            return;
          }
          setAnswer({
            call,
            attempt,
            data: undefined,
            status: undefined,
            timedOut: giveUp.aborted,
            problem: undefined,
          });
        }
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
