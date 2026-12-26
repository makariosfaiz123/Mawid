import { expect, liveConnection, test } from "./shop";

test("the dashboard needs a login", async ({ page }) => {
  await page.goto("/en/dashboard/appointments");
  await expect(page).toHaveURL(/\/en\/login\?next=/);
});

test("a public booking reaches the owner live, who cancels it", async ({
  page,
  shop,
  login,
}) => {
  const connected = liveConnection(page);
  await login();
  await connected;
  await page.waitForTimeout(500); // the hub answers the handshake

  await shop.book("Youssef Adel");
  const toast = page.getByRole("listitem").filter({ hasText: "New booking" });
  await expect(toast).toContainText("Youssef Adel");
  await toast.getByRole("button", { name: "Show" }).click();

  const panel = page.getByRole("dialog");
  await expect(
    panel.getByRole("heading", { name: "Youssef Adel" }),
  ).toBeVisible();
  await panel.getByRole("button", { name: "Cancel appointment" }).click();
  await panel.getByLabel("Reason (optional)").fill("Closed that day");
  await panel.getByRole("button", { name: "Yes, cancel it" }).click();
  await expect(panel.getByText("Cancelled by you")).toBeVisible();
  await expect(panel.getByText("Closed that day")).toBeVisible();

  await panel.getByRole("button", { name: "Close" }).click();
  await expect(
    page.getByRole("heading", { name: "No appointments on this day" }),
  ).toBeVisible();
});

test("the owner books for a customer by hand", async ({ page, login }) => {
  await login();
  await page.getByRole("link", { name: "Book for a customer" }).click();

  const dialog = page.getByRole("dialog");
  const tomorrow = new Date(Date.now() + 24 * 60 * 60 * 1000);
  await dialog
    .getByLabel("Day", { exact: true })
    .fill(tomorrow.toISOString().slice(0, 10));
  await dialog.getByRole("button", { name: "12:00 pm" }).click();
  await dialog.getByLabel("Customer name").fill("Nadia Fouad");
  await dialog.getByLabel("Mobile").fill("01112223334");
  await dialog.getByRole("button", { name: "Confirm booking" }).click();

  await expect(dialog).toBeHidden();
  await page.getByRole("button", { name: /Nadia Fouad/ }).click();
  await expect(page.getByRole("dialog")).toContainText("By you");
});
