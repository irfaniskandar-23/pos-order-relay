/** The reference engineering asks for: the Problem Details `traceId` of a failed call (screens spec, Errors). */
export function traceIdOf(problem: unknown) {
  if (typeof problem !== "object" || problem === null) {
    return undefined;
  }
  if (!("traceId" in problem)) {
    return undefined;
  }
  const traceId = problem.traceId;
  if (typeof traceId !== "string") {
    return undefined;
  }
  return traceId;
}

/** The Problem Details `detail` of a refused call, written for the person reading it. */
export function detailOf(problem: unknown) {
  if (typeof problem !== "object" || problem === null) {
    return undefined;
  }
  if (!("detail" in problem)) {
    return undefined;
  }
  const detail = problem.detail;
  if (typeof detail !== "string") {
    return undefined;
  }
  return detail;
}
