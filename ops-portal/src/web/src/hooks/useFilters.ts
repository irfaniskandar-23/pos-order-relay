import { useEffect, useState } from "react";
import { defaultPageSize, pageSizes } from "@/lib/pageSizes";
import { periods, type Period } from "@/lib/period";
import { allowsReason, keepsCause, type ReasonStatuses } from "@/lib/statuses";

/** The page's filters, as named in its URL and in `GET /api/orders` (ADR-0028 §5). */
export type Filters = {
  period: Period;
  date: string | undefined;
  merchant: string | undefined;
  store: string | undefined;
  platform: string | undefined;
  platformStoreId: string | undefined;
  status: string[];
  cause: string[];
  orderId: string | undefined;
  page: number;
  pageSize: number;
  countedAt: string | undefined;
  order: string | undefined;
};

function readOne(params: URLSearchParams, name: string) {
  const value = params.get(name);
  if (value === null || value === "") {
    return undefined;
  }
  return value;
}

function readPeriod(params: URLSearchParams): Period {
  const value = params.get("period");
  const known = periods.find((period) => period === value);
  if (known === undefined) {
    return "today";
  }
  return known;
}

function readPage(params: URLSearchParams) {
  const page = Number(params.get("page"));
  if (Number.isInteger(page) && page >= 1) {
    return page;
  }
  return 1;
}

function readPageSize(params: URLSearchParams) {
  const pageSize = Number(params.get("pageSize"));
  if (pageSizes.includes(pageSize)) {
    return pageSize;
  }
  return defaultPageSize;
}

function readFilters(search: string): Filters {
  const params = new URLSearchParams(search);
  return {
    period: readPeriod(params),
    date: readOne(params, "date"),
    merchant: readOne(params, "merchant"),
    store: readOne(params, "store"),
    platform: readOne(params, "platform"),
    platformStoreId: readOne(params, "platformStoreId"),
    status: params.getAll("status"),
    cause: params.getAll("cause"),
    orderId: readOne(params, "orderId"),
    page: readPage(params),
    pageSize: readPageSize(params),
    countedAt: readOne(params, "countedAt"),
    order: readOne(params, "order"),
  };
}

function addOne(
  params: URLSearchParams,
  name: string,
  value: string | undefined,
) {
  if (value !== undefined) {
    params.set(name, value);
  }
}

/** Writes only what differs from the defaults, so a plain page has a plain address. */
function writeSearch(filters: Filters) {
  const params = new URLSearchParams();
  if (filters.period !== "today") {
    params.set("period", filters.period);
  }
  addOne(params, "date", filters.date);
  addOne(params, "merchant", filters.merchant);
  addOne(params, "store", filters.store);
  addOne(params, "platform", filters.platform);
  addOne(params, "platformStoreId", filters.platformStoreId);
  for (const status of filters.status) {
    params.append("status", status);
  }
  for (const cause of filters.cause) {
    params.append("cause", cause);
  }
  addOne(params, "orderId", filters.orderId);
  if (filters.page !== 1) {
    params.set("page", String(filters.page));
  }
  if (filters.pageSize !== defaultPageSize) {
    params.set("pageSize", String(filters.pageSize));
  }
  addOne(params, "countedAt", filters.countedAt);
  addOne(params, "order", filters.order);
  return params.toString();
}

/** Reads the filters from the address bar, writes them back, and follows Back and Forward (ADR-0028 §5). */
export function useFilters(reasons: ReasonStatuses[]) {
  const [filters, setFilters] = useState(() =>
    readFilters(window.location.search),
  );

  useEffect(function followBackAndForward() {
    function onPopState() {
      setFilters(readFilters(window.location.search));
    }
    window.addEventListener("popstate", onPopState);
    return () => window.removeEventListener("popstate", onPopState);
  }, []);

  function change(next: Filters) {
    const search = writeSearch(next);
    let address = window.location.pathname;
    if (search !== "") {
      address = `${address}?${search}`;
    }
    window.history.pushState(null, "", address);
    setFilters(next);
  }

  /** A filter change shows its first page, counted fresh. */
  function narrow(changes: Partial<Filters>) {
    const next = { ...filters, ...changes, page: 1, countedAt: undefined };
    const causeAllowed = allowsReason(next.status);
    const causeFits = keepsCause(next.cause, next.status, reasons);
    if (!causeAllowed || !causeFits) {
      next.cause = [];
    }
    change(next);
  }

  /** Changing the merchant resets the store (screens spec, Filters and search). */
  function pickMerchant(merchant: string | undefined) {
    narrow({ merchant, store: undefined, platformStoreId: undefined });
  }

  /** A card sets the status and clears the search (screens spec, Cards). */
  function pickCard(status: string[]) {
    narrow({ status, orderId: undefined });
  }

  /** A store chip shows that store's orders needing attention (screens spec, Cards). */
  function pickStore(merchant: string, store: string) {
    narrow({
      merchant,
      store,
      platformStoreId: undefined,
      status: ["needsAttention"],
      orderId: undefined,
    });
  }

  function setPeriod(period: Period) {
    narrow({ period, date: undefined });
  }

  function setDate(date: string) {
    narrow({ date });
  }

  function setPlatform(platform: string | undefined) {
    narrow({ platform, platformStoreId: undefined });
  }

  function setStore(store: string | undefined) {
    narrow({ store });
  }

  function setStatus(status: string[]) {
    narrow({ status });
  }

  function setCause(cause: string[]) {
    narrow({ cause });
  }

  function search(orderId: string | undefined) {
    narrow({ orderId });
  }

  /** Keeps the merchant and the period, the page's scope (screens spec, Filters and search). */
  function clearFilters() {
    narrow({
      store: undefined,
      platform: undefined,
      platformStoreId: undefined,
      status: [],
      cause: [],
      orderId: undefined,
    });
  }

  /** Paging keeps the count's moment, so new orders don't shift the rows between pages (API contract). */
  function goToPage(page: number, countedAt: string) {
    change({ ...filters, page, countedAt });
  }

  /** A new size starts at page 1 and keeps the count's moment, so no number moves (screens spec, Table). */
  function setPageSize(pageSize: number, countedAt: string) {
    change({ ...filters, pageSize, page: 1, countedAt });
  }

  function forgetCountedAt() {
    if (filters.countedAt !== undefined) {
      change({ ...filters, countedAt: undefined });
    }
  }

  function openOrder(platform: string, platformOrderId: string) {
    change({ ...filters, order: `${platform}/${platformOrderId}` });
  }

  function closeOrder() {
    change({ ...filters, order: undefined });
  }

  return {
    filters,
    pickMerchant,
    pickCard,
    pickStore,
    setPeriod,
    setDate,
    setPlatform,
    setStore,
    setStatus,
    setCause,
    search,
    clearFilters,
    goToPage,
    setPageSize,
    forgetCountedAt,
    openOrder,
    closeOrder,
  };
}
