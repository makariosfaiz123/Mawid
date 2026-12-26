import AxeBuilder from "@axe-core/playwright";
import type { Page } from "@playwright/test";
import { expect, test } from "./shop";

const WIDTHS = [320, 360, 390, 768, 1024, 1440, 1920];

/** Serious problems only a browser can find: missing names, wrong roles, weak contrast. */
async function expectAccessible(page: Page) {
  const { violations } = await new AxeBuilder({ page })
    .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"])
    .analyze();
  expect
    .soft(
      violations.map(({ id, nodes }) => ({
        id,
        nodes: nodes.slice(0, 5).map((node) => node.html.slice(0, 160)),
      })),
    )
    .toEqual([]);
}

async function expectToFit(page: Page) {
  const height = page.viewportSize()?.height ?? 900;
  for (const width of WIDTHS) {
    await page.setViewportSize({ width, height });
    await expect
      .poll(() => page.evaluate(() => document.documentElement.scrollWidth), {
        message: `no sideways scrolling at ${width}px`,
      })
      .toBeLessThanOrEqual(width);
  }
}

/** Everything in its final place, as for someone who asked for less motion. */
async function open(page: Page, path: string, dark: boolean) {
  await page.emulateMedia({ reducedMotion: "reduce" });
  await page.addInitScript(
    (theme) => localStorage.setItem("mawid-theme", theme),
    dark ? "dark" : "light",
  );
  await page.goto(path);
  await page.waitForLoadState("networkidle");
}

for (const dark of [false, true]) {
  const look = dark ? "dark" : "light";

  test(`public pages are accessible and fit every screen, ${look}`, async ({
    page,
    shop,
  }) => {
    test.slow();
    for (const path of [
      "/ar",
      "/en/login",
      "/ar/register",
      `/ar/b/${shop.slug}`,
      "/en/no-such-page",
    ]) {
      await test.step(path, async () => {
        const size = page.viewportSize();
        await open(page, path, dark);
        await expectAccessible(page);
        await expectToFit(page);
        if (size) await page.setViewportSize(size);
      });
    }
  });

  test(`the dashboard is accessible and fits every screen, ${look}`, async ({
    page,
    shop,
    login,
  }) => {
    test.slow();
    const date = await shop.book("Youssef Adel");
    await login();
    for (const path of [
      "/ar/dashboard",
      `/ar/dashboard/appointments?date=${date}`,
      `/en/dashboard/appointments?view=week&date=${date}`,
      "/ar/dashboard/appointments?book=1",
      "/en/dashboard/services",
      "/ar/dashboard/staff",
      "/en/dashboard/share",
      "/ar/dashboard/settings",
    ]) {
      await test.step(path, async () => {
        const size = page.viewportSize();
        await open(page, path, dark);
        await expectAccessible(page);
        await expectToFit(page);
        if (size) await page.setViewportSize(size);
      });
    }
  });
}
