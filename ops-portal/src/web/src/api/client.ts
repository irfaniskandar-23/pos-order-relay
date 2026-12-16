import createClient from "openapi-fetch";
import type { paths } from "./schema";

/** The only code that knows the API's URLs; every path and reply is typed from OpsPortal.Api.json (ADR-0028 §3). */
export const api = createClient<paths>();
