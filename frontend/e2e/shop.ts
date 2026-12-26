import { randomBytes } from "node:crypto";
import { test as base, expect, type Page } from "@playwright/test";

const API = `${process.env.E2E_API_URL ?? "http://localhost:8080"}/api/v1`;
const DAY_MS = 24 * 60 * 60 * 1000;

export type Shop = Awaited<ReturnType<typeof createShop>>;

async function call<T>(
  method: string,
  path: string,
  body?: unknown,
  headers: Record<string, string> = {},
): Promise<T> {
  const response = await fetch(API + path, {
    method,
    headers: { "Content-Type": "application/json", ...headers },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  if (!response.ok) {
    throw new Error(`${method} ${path}: ${response.status} ${text}`);
  }
  return (text ? JSON.parse(text) : null) as T;
}

/** A new shop that is open every day, with an owner nobody else uses. */
async function createShop() {
  const id = randomBytes(5).toString("hex");
  const owner = { email: `e2e-${id}@example.com`, password: `Shop-${id}-1` };
  const slug = `e2e-${id}`;
  const name = "Corner Salon";

  const { accessToken } = await call<{ accessToken: string }>(
    "POST",
    "/auth/register",
    { ...owner, fullName: "Mona Adel" },
  );
  const auth = { Authorization: `Bearer ${accessToken}` };
  const contact = { name, slug, phone: "01012345678", address: "12 Nile St" };
  await call(
    "POST",
    "/owner/business",
    { ...contact, description: null, timeZoneId: null },
    auth,
  );
  const saved = await call<object>("GET", "/owner/business", undefined, auth);
  await call(
    "PUT",
    "/owner/business",
    { ...saved, cancellationCutoffMinutes: 0, isActive: true },
    auth,
  );
  const service = await call<{ id: string }>(
    "POST",
    "/owner/services",
    { name: "Haircut", durationMinutes: 30, price: 150 },
    auth,
  );
  const staff = await call<{ id: string }>(
    "POST",
    "/owner/staff",
    { name: "Karim" },
    auth,
  );
  await call(
    "PUT",
    `/owner/staff/${staff.id}/services`,
    { serviceIds: [service.id] },
    auth,
  );
  await call(
    "PUT",
    `/owner/staff/${staff.id}/working-hours`,
    {
      intervals: Array.from({ length: 7 }, (_, dayOfWeek) => ({
        dayOfWeek,
        start: "10:00",
        end: "20:00",
      })),
    },
    auth,
  );

  /** A customer books on the public side, without the page. Returns the date, two days ahead. */
  async function book(customer: string) {
    const date = new Date(Date.now() + 2 * DAY_MS).toISOString().slice(0, 10);
    const { slots } = await call<{ slots: { startUtc: string }[] }>(
      "GET",
      `/public/businesses/${slug}/availability/slots?serviceId=${service.id}&date=${date}`,
    );
    await call(
      "POST",
      `/public/businesses/${slug}/appointments`,
      {
        serviceId: service.id,
        staffId: null,
        startUtc: slots[0].startUtc,
        customer: {
          name: customer,
          phone: "01099988877",
          email: "customer@example.com",
        },
        language: "en",
        notes: null,
      },
      { "Idempotency-Key": randomBytes(12).toString("hex") },
    );
    return date;
  }

  return { slug, name, owner, book };
}

export const test = base.extend<{ shop: Shop; login: () => Promise<void> }>({
  shop: async ({}, provide) => provide(await createShop()),
  login: async ({ page, shop }, provide) =>
    provide(async () => {
      await page.goto("/en/login");
      await page.getByLabel("Email").fill(shop.owner.email);
      await page
        .getByLabel("Password", { exact: true })
        .fill(shop.owner.password);
      await page.getByRole("button", { name: "Log in" }).click();
      await expect(
        page.getByRole("heading", { name: "Your shop is open for booking" }),
      ).toBeVisible();
    }),
});

/** Resolves when the owner's live connection is up, so that an event sent afterwards has someone to reach. */
export const liveConnection = (page: Page) =>
  page.waitForEvent("websocket", (socket) =>
    socket.url().includes("/hubs/owner"),
  );

export { expect };
