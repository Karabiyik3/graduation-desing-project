/** Shared paging request (matches backend PageRequest) */
export interface PageRequest {
  page: number;
  pageSize: number;
}

/** Shared paging response (matches backend PageResult<T>) */
export interface PageResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  queriedAtUtc: string;
}

/** Backend problem+json error shape */
export interface ProblemDetails {
  type?: string;
  title: string;
  status: number;
  detail?: string;
  code?: string;
  correlationId?: string;
  errors?: Record<string, string[]>;
}
