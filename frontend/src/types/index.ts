/** Ortak sayfalama isteği (backend PageRequest ile eşleşir) */
export interface PageRequest {
  page: number;
  pageSize: number;
}

/** Ortak sayfalama yanıtı (backend PageResult<T> ile eşleşir) */
export interface PageResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  queriedAtUtc: string;
}

/** Backend problem+json hata yapısı */
export interface ProblemDetails {
  type?: string;
  title: string;
  status: number;
  detail?: string;
  code?: string;
  correlationId?: string;
  errors?: Record<string, string[]>;
}
