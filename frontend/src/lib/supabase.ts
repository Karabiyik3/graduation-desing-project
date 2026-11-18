import type { SupabaseClient } from "@supabase/supabase-js";

let client: Promise<SupabaseClient> | null = null;

/** İstemci yalnızca live modunda, ilk ihtiyaçta yüklenir. */
export function getSupabase(): Promise<SupabaseClient> {
  client ??= (async () => {
    const key = import.meta.env.VITE_SUPABASE_ANON_KEY;
    if (!key) {
      throw new Error("VITE_SUPABASE_ANON_KEY tanımlı değil.");
    }
    const { createClient } = await import("@supabase/supabase-js");
    return createClient(import.meta.env.VITE_SUPABASE_URL || "http://127.0.0.1:54321", key);
  })();
  return client;
}
