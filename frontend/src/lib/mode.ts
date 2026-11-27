/** demo: in-browser synthetic data. live: Supabase session + ERP API. */
export const DATA_MODE: "demo" | "live" = import.meta.env.VITE_DATA_MODE === "live" ? "live" : "demo";
export const LIVE = DATA_MODE === "live";
