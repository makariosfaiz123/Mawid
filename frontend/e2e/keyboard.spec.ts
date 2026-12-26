import type { Locator, Page } from "@playwright/test";
import { expect, test } from "./shop";

/** Presses Tab until the element has the focus, as someone without a mouse would. */
async function tabTo(page: Page, target: Locator) {
  await expect(target).toBeVisible();
  for (let presses = 0; presses < 60; presses++) {
    if (await target.evaluate((node) => node === document.activeElement)) {
      return;
    }
    await page.keyboard.press("Tab");
  }
  throw new Error(`Tab never reached ${target}`);
}

async function press(page: Page, target: Locator) {
  await tabTo(page, target);
  await page.keyboard.press("Enter");
}

test("a visitor books and cancels with the keyboard only", async ({
  page,
  shop,
}) => {
  await page.goto(`/en/b/${shop.slug}`);
  await press(page, page.getByRole("button", { name: /Haircut/ }));
  await press(page, page.getByRole("button", { name: "Karim" }));

  // One day of the calendar is in the Tab order; the arrow keys move between days.
  const days = page
    .getByRole("gridcell")
    .getByRole("button", { disabled: false });
  await tabTo(page, days.first());
  await page.keyboard.press("ArrowRight");
  await expect(days.nth(1)).toBeFocused();
  await page.keyboard.press("Enter");
  await press(page, page.locator("[data-start]").first());

  for (const [label, value] of [
    ["Name", "Salma Hany"],
    ["Mobile number", "01012345678"],
    ["Email", "salma@example.com"],
  ]) {
    await tabTo(page, page.getByLabel(label));
    await page.keyboard.type(value);
  }
  await page.keyboard.press("Enter");
  await press(page, page.getByRole("button", { name: "Confirm booking" }));

  await press(page, page.getByRole("link", { name: "View or cancel booking" }));
  await press(page, page.getByRole("button", { name: "Cancel appointment" }));
  await press(page, page.getByRole("button", { name: "Yes, cancel it" }));
  await expect(
    page.getByRole("heading", { name: "Your appointment is cancelled" }),
  ).toBeVisible();
});

test("the owner's panels close with Escape and give the focus back", async ({
  page,
  shop,
  login,
}) => {
  const date = await shop.book("Youssef Adel");
  await login();
  await page.goto(`/en/dashboard/appointments?date=${date}`);
  const panel = page.getByRole("dialog");

  for (const opener of [
    page.getByRole("button", { name: /Youssef Adel/ }),
    page.getByRole("button", { name: "Book for a customer" }),
  ]) {
    await press(page, opener);
    await expect(panel).toBeVisible();
    for (let presses = 0; presses < 15; presses++) {
      await page.keyboard.press("Tab");
      const isInside = await panel.evaluate((node) =>
        node.contains(document.activeElement),
      );
      expect(isInside).toBe(true);
    }
    await page.keyboard.press("Escape");
    await expect(panel).toBeHidden();
    await expect(opener).toBeFocused();
  }
});

test("the owner books for a customer with the keyboard only", async ({
  page,
  login,
}) => {
  await login();
  await press(page, page.getByRole("link", { name: "Book for a customer" }));
  const dialog = page.getByRole("dialog");
  const tomorrow = new Date(Date.now() + 24 * 60 * 60 * 1000);
  await dialog
    .getByLabel("Day", { exact: true })
    .fill(tomorrow.toISOString().slice(0, 10));
  await press(page, dialog.getByRole("button", { name: "12:00 pm" }));
  await tabTo(page, dialog.getByLabel("Customer name"));
  await page.keyboard.type("Nadia Fouad");
  await tabTo(page, dialog.getByLabel("Mobile"));
  await page.keyboard.type("01112223334");
  await page.keyboard.press("Enter");
  await expect(dialog).toBeHidden();
  await expect(page.getByRole("button", { name: /Nadia Fouad/ })).toBeVisible();
});
