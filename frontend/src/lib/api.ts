import { getSupabase } from "@/lib/supabase";
import type { ProblemDetails } from "@/types";

const API_BASE_URL = import.meta.env.VITE_API_BASE_URL || "/api";

export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;

  constructor(problem: ProblemDetails) {
    super(problem.detail || problem.title);
    this.name = "ApiError";
    this.status = problem.status;
    this.problem = problem;
  }
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const supabase = await getSupabase();
  const { data } = await supabase.auth.getSession();
  const response = await fetch(`${API_BASE_URL}${path}`, {
    method,
    headers: {
      Accept: "application/json",
      ...(body === undefined ? {} : { "Content-Type": "application/json" }),
      ...(data.session ? { Authorization: `Bearer ${data.session.access_token}` } : {}),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  if (!response.ok) {
    const isJson = (response.headers.get("Content-Type") ?? "").includes("json");
    if (response.status === 413) throw new ApiError({ title: "Request too large", status: 413, detail: "The upload is too large. Files can be at most 2 MB." });
    throw new ApiError(
      isJson
        ? ((await response.json()) as ProblemDetails)
        : { title: "Request failed", status: response.status, detail: response.statusText },
    );
  }
  return response.status === 204 ? (undefined as T) : ((await response.json()) as T);
}

/** Authenticated binary download (e.g. an uploaded CV). */
export async function apiBlob(path: string): Promise<Blob> {
  const supabase = await getSupabase();
  const { data } = await supabase.auth.getSession();
  const response = await fetch(`${API_BASE_URL}${path}`, {
    headers: data.session ? { Authorization: `Bearer ${data.session.access_token}` } : {},
  });
  if (!response.ok) throw new ApiError({ title: "Download failed", status: response.status, detail: response.statusText });
  return response.blob();
}

export const api = {
  get: <T,>(path: string) => request<T>("GET", path),
  post: <T,>(path: string, body?: unknown) => request<T>("POST", path, body),
  put: <T,>(path: string, body: unknown) => request<T>("PUT", path, body),
  delete: <T,>(path: string) => request<T>("DELETE", path),
};
