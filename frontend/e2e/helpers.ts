import { expect, type Page } from "@playwright/test";

export async function signIn(page: Page, role: string) {
  await page.goto("/login");
  await page.getByRole("button", { name: "Demo", exact: true }).click();
  await page.getByRole("button", { name: new RegExp(role) }).click();
  await expect(page.locator("main")).toBeVisible();
}

/** Demo data lives in memory, so later steps switch role in the same tab. */
export async function switchRole(page: Page, role: string) {
  await page.locator("header button[aria-haspopup='menu']").last().click();
  await page.getByRole("menuitem", { name: new RegExp(role) }).click();
}
