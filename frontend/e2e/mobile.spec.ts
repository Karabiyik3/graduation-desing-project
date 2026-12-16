import { expect, test } from "@playwright/test";
import { signIn } from "./helpers";

test("tables render as cards on a phone", async ({ page }) => {
  await signIn(page, "Warehouse Officer");
  await page.goto("/inventory");
  await expect(page.getByRole("list", { name: "Stock balances" })).toBeVisible();
  await expect(page.getByRole("table")).toBeHidden();
});
