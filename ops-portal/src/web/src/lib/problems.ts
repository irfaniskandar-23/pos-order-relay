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
