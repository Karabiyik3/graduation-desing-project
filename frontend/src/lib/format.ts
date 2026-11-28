const moneyFormat = new Intl.NumberFormat("en-US", { style: "currency", currency: "TRY", currencyDisplay: "narrowSymbol" });
const qtyFormat = new Intl.NumberFormat("en-US", { maximumFractionDigits: 4 });
const dateFormat = new Intl.DateTimeFormat("en-GB", { day: "2-digit", month: "short", year: "numeric" });
const dateTimeFormat = new Intl.DateTimeFormat("en-GB", { dateStyle: "short", timeStyle: "short" });

export const money = (value: number) => moneyFormat.format(value);
export const qty = (value: number) => qtyFormat.format(value);
/** "1 day", "3 days"; irregular plurals pass their own form. */
export const plural = (count: number, one: string, many = `${one}s`) => `${qtyFormat.format(count)} ${Math.abs(count) === 1 ? one : many}`;
/** In live mode, dates the API does not provide arrive empty. */
export const date = (iso: string) => (iso ? dateFormat.format(new Date(iso.length === 10 ? `${iso}T12:00:00` : iso)) : "—");
export const dateTime = (iso: string) => (iso ? dateTimeFormat.format(new Date(iso)) : "—");

export const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100;
export const round4 = (value: number) => Math.round((value + Number.EPSILON) * 10000) / 10000;
