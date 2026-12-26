import { expect, test } from "./shop";

test("a visitor books, opens the link and cancels", async ({ page, shop }) => {
  await page.goto(`/en/b/${shop.slug}`);
  await expect(page.getByRole("heading", { name: shop.name })).toBeVisible();

  await page.getByRole("button", { name: /Haircut/ }).click();
  await page.getByRole("button", { name: "Karim" }).click();
  // The second open day: today can run out of times while the test is on its way.
  await page
    .getByRole("gridcell")
    .getByRole("button", { disabled: false })
    .nth(1)
    .click();
  await page.locator("[data-start]").first().click();

  await page.getByRole("button", { name: "Review booking" }).click();
  await expect(page.getByText("Enter a name of 2 to 100")).toBeVisible();
  await page.getByLabel("Name").fill("Salma Hany");
  await page.getByLabel("Mobile number").fill("01012345678");
  await page.getByLabel("Email").fill("salma@example.com");
  await page.getByRole("button", { name: "Review booking" }).click();

  await expect(page.getByText("salma@example.com")).toBeVisible();
  await page.getByRole("button", { name: "Confirm booking" }).click();
  await expect(
    page.getByRole("heading", { name: "Your booking is confirmed" }),
  ).toBeVisible();

  await page.getByRole("link", { name: "View or cancel booking" }).click();
  await page.getByRole("button", { name: "Cancel appointment" }).click();
  await page.getByRole("button", { name: "Yes, cancel it" }).click();
  await expect(
    page.getByRole("heading", { name: "Your appointment is cancelled" }),
  ).toBeVisible();
});

test("the page opens in Arabic, right to left", async ({ page, shop }) => {
  await page.goto(`/b/${shop.slug}`);
  await expect(page).toHaveURL(`/ar/b/${shop.slug}`);
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(
    page.getByRole("heading", { name: "ما الخدمة التي تريدها؟" }),
  ).toBeVisible();
});
