import { expect, test } from "@playwright/test";

test("server-side blockchain API can reach the backend", async ({ request }) => {
  const response = await request.get("/api/getblockchaininfo");
  expect(response.ok()).toBe(true);
  expect(await response.json()).toBeTruthy();
});

test("block height navigation and browser back restore the home page", async ({ page }) => {
  await page.goto("/main");

  const blockLink = page.locator("a[href^=\"/main/block-height/\"]").first();
  await expect(blockLink).toBeVisible();
  const blockHeight = (await blockLink.textContent() ?? "").trim().replace("#", "");

  await blockLink.click();
  await expect(page).toHaveURL(new RegExp(`/main/block-height/${blockHeight}$`));
  await expect(page.locator("main h1").first()).toContainText(`#${blockHeight}`);

  await page.goBack();
  await expect(page).toHaveURL(/\/main$/);
  await expect(page.locator("a[href^=\"/main/block-height/\"]").first()).toBeVisible();
});

test("network summary shows indexed height and zero algorithm counts", async ({ page }) => {
  await page.routeWebSocket("**/api/events**", (socket) => {
    socket.onMessage((message) => {
      if (typeof message === "string" && message.includes("\"protocol\"")) {
        socket.send("{}\u001E");
        socket.send(`${JSON.stringify({
          type: 1,
          target: "backgroundInfoUpdated",
          arguments: [12345, { start: 0, finish: 0, period: 0, startblock: 0, endblock: 0, pos: 0, progpow: 0, randomx: 0, sha256d: 0 }],
        })}\u001E`);
      }
    });
  });

  await page.goto("/main");
  const indexedHeight = page.getByText("Last Indexed Block", { exact: true }).locator("../..");
  await expect(indexedHeight).toContainText("12345");
  const blockSplit = page.locator("main div.rounded").filter({
    has: page.getByText("Block split (24 hr.)", { exact: true }),
  });
  await expect(blockSplit.locator("div.flex.justify-between")).toHaveCount(4);
  for (const row of await blockSplit.locator("div.flex.justify-between").all())
    await expect(row).toContainText("0 (0.00%)");
});

test("network supply handles fractional totals, arbitrary ordering, and missing totals", async ({ page }) => {
  let sendSupply: ((total: boolean, moneySupply: number) => void) | undefined;
  await page.routeWebSocket("**/api/events**", (socket) => {
    socket.onMessage((message) => {
      if (typeof message === "string" && message.includes("\"protocol\""))
        socket.send("{}\u001E");
    });
    sendSupply = (total, moneySupply) => socket.send(`${JSON.stringify({
      type: 1,
      target: "blockchainInfoUpdated",
      arguments: [{
        chain: "main",
        blocks: 10,
        moneysupply: moneySupply,
        zerocoinsupply: [
          ...(total ? [{ denom: "total", amount: 75000000, percent: 0 }] : []),
          { denom: "1", amount: 50000000, percent: 0 },
        ],
        bestblockhash: "test",
        difficulty_pos: 1,
        difficulty_progpow: 1,
        difficulty_randomx: 1,
        difficulty_sha256d: 1,
        mediantime: 1600000000,
        size_on_disk: 1,
        next_super_block: 1,
      }],
    })}\u001E`);
  });

  await page.goto("/main");
  await expect.poll(() => sendSupply !== undefined).toBe(true);
  await expect(page.getByText("Median Block Time", { exact: true })).toBeVisible();
  const total = page.getByText("Zerocoin total", { exact: true }).locator("../..");
  sendSupply!(true, 10000000000);
  await expect(total).toContainText("0.75 (0.75%)");
  await expect(page.getByText("1-denom", { exact: true })).toBeVisible();
  await expect(page.getByText("total-denom", { exact: true })).toHaveCount(0);

  sendSupply!(false, 10000000000);
  await expect(total).toContainText("unknown");
  await expect(page.getByText("1-denom", { exact: true })).toBeVisible();

  sendSupply!(true, 0);
  await expect(total).toContainText("0.75 (unknown)");
  await expect(page.locator("main")).not.toContainText("Infinity");
});

for (const path of ["/main", "/main/blocks"]) {
  test(`block ages refresh immediately when ${path} becomes visible`, async ({ page }) => {
    const now = Math.floor(Date.now() / 1000) * 1000;
    await page.clock.install({ time: new Date(now) });
    let sendBlock: ((height: number) => void) | undefined;
    await page.routeWebSocket("**/api/events**", (socket) => {
      socket.onMessage((message) => {
        if (typeof message === "string" && message.includes("\"protocol\""))
          socket.send("{}\u001E");
      });
      sendBlock = height => socket.send(`${JSON.stringify({
        type: 1,
        target: "blocksUpdated",
        arguments: [{ height, size: 100, weight: 100, proofType: 5, time: now / 1000, medianTime: now / 1000, txCount: 1 }],
      })}\u001E`);
    });

    await page.goto(path);
    const links = page.locator("main a[href^=\"/main/block-height/\"]");
    await expect(links.first()).toBeVisible();
    await expect.poll(() => sendBlock !== undefined).toBe(true);
    const height = Number((await links.first().textContent())!.trim().replace("#", "")) + 1;
    sendBlock!(height);

    const row = page.locator(`[id="block-${height}"]`);
    const desktopAge = row.locator(":scope > div.hidden.md\\:block").nth(1);
    await expect(desktopAge).toHaveText("0 sec.");
    await page.clock.fastForward(2000);
    await expect(desktopAge).toHaveText("2 sec.");
    await page.clock.pauseAt(new Date(await page.evaluate(() => Date.now()) + 100));
    await page.clock.setFixedTime(new Date(now + 20_000));
    await page.evaluate(() => document.dispatchEvent(new Event("visibilitychange")));
    await expect(desktopAge).toHaveText("20 sec.");

    await page.setViewportSize({ width: 390, height: 844 });
    await expect(row.getByRole("button")).toContainText("20 sec.");
  });
}

for (const path of ["/main", "/main/blocks"]) {
  test(`live block updates preserve a unique newest-first list on ${path}`, async ({ page }) => {
    let sendBlock: ((height: number, size: number) => void) | undefined;
    await page.routeWebSocket("**/api/events**", (socket) => {
      socket.onMessage((message) => {
        if (typeof message === "string" && message.includes("\"protocol\""))
          socket.send("{}\u001E");
      });
      sendBlock = (height, size) => socket.send(`${JSON.stringify({
        type: 1,
        target: "blocksUpdated",
        arguments: [{ height, size, weight: 100, proofType: 5, time: 1600000000, medianTime: 1600000000, txCount: 1 }],
      })}\u001E`);
    });

    await page.goto(path);
    const links = page.locator("main a[href^=\"/main/block-height/\"]");
    await expect(links.first()).toBeVisible();
    await expect.poll(() => sendBlock !== undefined).toBe(true);
    const initial = (await links.allTextContents()).map(text => text.trim());
    const tip = Number(initial[0]?.trim().replace("#", ""));
    expect(initial.length).toBeGreaterThan(1);

    sendBlock!(tip - 100, 123456788);
    sendBlock!(tip, 123456789);
    await expect(page.locator(`[id="block-${tip}"]`).first()).toContainText("123456789");
    await expect.poll(async () => (await links.allTextContents()).map(text => text.trim())).toEqual(initial);

    sendBlock!(tip + 1, 123456790);
    await expect(links.first()).toHaveText(`#${tip + 1}`);
    expect((await links.allTextContents()).map(text => text.trim())).toEqual([`#${tip + 1}`, ...initial.slice(0, -1)]);
  });
}

test("live updates reconnect after an initial connection failure", async ({ page }) => {
  let negotiations = 0;
  await page.route("**/api/events/negotiate?*", async (route) => {
    negotiations++;
    if (negotiations === 1)
      await route.fulfill({ status: 503 });
    else
      await route.continue();
  });
  await page.routeWebSocket("**/api/events**", (socket) => {
    socket.onMessage((message) => {
      if (typeof message === "string" && message.includes("\"protocol\"")) {
        socket.send("{}\u001E");
        socket.send(`${JSON.stringify({
          type: 1,
          target: "backgroundInfoUpdated",
          arguments: [12345, { start: 0, finish: 0, period: 0, startblock: 0, endblock: 0, pos: 1, progpow: 0, randomx: 0, sha256d: 0 }],
        })}\u001E`);
      }
    });
  });

  await page.goto("/main");
  await expect(page.getByText("Last Indexed Block", { exact: true }).locator("../.."))
    .toContainText("12345", { timeout: 15000 });
  expect(negotiations).toBeGreaterThanOrEqual(2);
});

test("block view transaction count matches its transaction rows", async ({ page }) => {
  await page.goto("/main/block-height/4147822");
  await expect(page.locator("main h1").first()).toContainText("#4147822");

  const content = await page.locator("main").getByText("Transactions", { exact: true }).first().locator("..").textContent() ?? "";
  const countMatch = content.match(/Transactions\s*(\d+)/);
  expect(countMatch).not.toBeNull();
  expect(Number(countMatch?.[1])).toBe(await page.locator("main h2").count());
});

test("multiple transactions on a block do not create duplicate element IDs", async ({ page }) => {
  await page.goto("/main/block-height/4147822");
  await expect(page.locator("main h2")).toHaveCount(2);
  const ids = await page.locator("main [id]").evaluateAll(elements => elements.map(element => element.id));
  expect(new Set(ids).size).toBe(ids.length);
});

test("block details show size in bytes separately from weight", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  const responsePromise = page.waitForResponse(response =>
    response.url().endsWith("/api/block") && response.request().method() === "POST",
  );
  await page.locator("a[href^=\"/main/block-height/\"]").first().click();
  const response = await responsePromise;
  expect(response.ok()).toBeTruthy();
  const { block } = await response.json();
  expect(block.size).not.toBe(block.weight);

  const size = page.locator("main div.grid").filter({ has: page.getByText("Size (bytes)", { exact: true }) }).last();
  const weight = page.locator("main div.grid").filter({ has: page.getByText("Weight (wu)", { exact: true }) }).last();
  await expect(size).toContainText(String(block.size));
  await expect(weight).toContainText(String(block.weight));
});

test("block confirmations tooltip supports keyboard focus and Escape", async ({ page }) => {
  await page.goto("/main/block-height/4147832");
  await page.waitForLoadState("networkidle");
  const trigger = page.locator("button[aria-describedby=\"tooltip-confirmations\"]");
  const tooltip = page.locator("#tooltip-confirmations");
  await trigger.focus();
  await expect(tooltip).toHaveAttribute("data-show", "");
  await trigger.press("Escape");
  await expect(tooltip).not.toHaveAttribute("data-show");
});

test("transaction output highlights follow fragment navigation and browser back", async ({ page }) => {
  await page.goto("/main/tx/4de06e518325e7b4b8c24248f4398b2d0a094f7cc26117d28fe331cef63d62f9#output-0");
  await page.waitForLoadState("networkidle");
  const firstOutput = page.locator("#output-0");
  const secondOutput = page.locator("#output-1");
  await expect(firstOutput).toHaveClass(/(?:^|\s)outline(?:\s|$)/);
  await page.evaluate(() => {
    window.location.hash = "#output-1";
  });
  await expect(secondOutput).toHaveClass(/(?:^|\s)outline(?:\s|$)/);
  await expect(firstOutput).not.toHaveClass(/(?:^|\s)outline(?:\s|$)/);
  await page.goBack();
  await expect(firstOutput).toHaveClass(/(?:^|\s)outline(?:\s|$)/);
  await expect(secondOutput).not.toHaveClass(/(?:^|\s)outline(?:\s|$)/);
});

test("inputs link to previous outputs even when no address is available", async ({ page }) => {
  const previousTx = "26f752f9f90def452b68a5f204c422a401b986d033e443c3d38e6e5228ea2eef";
  await page.goto("/main/block-height/4147832");
  await page.waitForLoadState("networkidle");
  await page.route("**/api/tx", async (route) => {
    if (route.request().postDataJSON().hash === previousTx) {
      await route.continue();
      return;
    }
    const response = await route.fetch();
    const transaction = await response.json();
    await route.fulfill({
      response,
      json: {
        ...transaction,
        transaction: {
          ...transaction.transaction,
          isBasecoin: false,
          inputs: [{
            type: 0,
            prevOutTx: previousTx,
            prevOutNum: 0,
            prevOutAddresses: null,
            prevOutAmount: -1,
          }],
        },
      },
    });
  });
  await page.locator("main h2 a[href*=\"/tx/\"]").first().click();
  await page.locator("#input-0").getByRole("link").click();
  await expect(page).toHaveURL(new RegExp(`/tx/${previousTx}#output-0$`));
  await expect(page.locator("#output-0")).toHaveClass(/(?:^|\s)outline(?:\s|$)/);
});

test("transaction details show the virtual size when it differs", async ({ page }) => {
  await page.goto("/main/block-height/4147832");
  await page.waitForLoadState("networkidle");
  await page.route("**/api/tx", async (route) => {
    const response = await route.fetch();
    const transaction = await response.json();
    await route.fulfill({ response, json: { ...transaction, size: 200, vSize: 150 } });
  });
  await page.locator("main h2 a[href*=\"/tx/\"]").first().click();
  await expect(page.getByText("150 vB", { exact: false })).toBeVisible();
});

for (const locktime of [499_999_999, 500_000_000]) {
  test(`transaction locktime ${locktime} uses the correct unit`, async ({ page }) => {
    await page.goto("/main/block-height/4147832");
    await page.waitForLoadState("networkidle");
    await page.route("**/api/tx", async (route) => {
      const response = await route.fetch();
      const transaction = await response.json();
      await route.fulfill({ response, json: { ...transaction, locktime } });
    });
    await page.locator("main h2 a[href*=\"/tx/\"]").first().click();
    const value = page.getByText("Locktime", { exact: true }).locator("xpath=following-sibling::div[1]");
    if (locktime < 500_000_000) {
      await expect(value).toHaveText(`Block #${locktime}`);
    }
    else {
      const expected = await page.evaluate((timestamp) => {
        const date = new Date(timestamp * 1000);
        return `${date.toLocaleDateString("en-US")} ${date.toLocaleTimeString("en-US")}`;
      }, locktime);
      await expect(value).toHaveText(expected);
    }
  });
}

test("transaction confirmations never display a negative count", async ({ page }) => {
  await page.goto("/main/block-height/4147832");
  await page.waitForLoadState("networkidle");
  await page.route("**/api/tx", async (route) => {
    const response = await route.fetch();
    const transaction = await response.json();
    await route.fulfill({ response, json: { ...transaction, confirmed: true, blockHeight: 2_147_483_647 } });
  });
  await page.locator("main h2 a[href*=\"/tx/\"]").first().click();
  const confirmations = page.getByText("Confirmations", { exact: true }).locator("xpath=following-sibling::div[1]");
  await expect(confirmations).toHaveText("0");
});

test("invalid and nonexistent block links show the not-found page", async ({ page }) => {
  for (const route of [
    "/main/block-height/999999999",
    "/main/block-height/notanumber",
    "/main/block/invalid",
    `/main/block/${"0".repeat(64)}`,
  ]) {
    await page.goto(route);
    await expect(page).toHaveURL(/\/main\/search\/notfound$/);
    await expect(page.locator("main h1").first()).toContainText("Not found");
  }
});

test("unknown chain URLs do not display main-chain data", async ({ page }) => {
  for (const route of ["/invalid", "/invalid/blocks", "/invalid/block-height/4147832"]) {
    const response = await page.goto(route);
    expect(response?.status()).toBe(404);
    await expect(page.locator("main h1").first()).toContainText("Error 404");
  }
});

test("malformed pagination and sorting URLs do not silently show another page", async ({ page }) => {
  for (const route of [
    "/main/blocks/0/desc",
    "/main/blocks/abc/desc",
    "/main/blocks/1/nope",
    "/main/unconfirmed-tx/0",
    "/main/block-height/4147822/0",
  ]) {
    const response = await page.goto(route);
    expect(response?.status()).toBe(404);
    await expect(page.locator("main h1").first()).toContainText("Error 404");
  }
});

test("the error page home link works as a normal browser link", async ({ page, context }) => {
  await page.goto("/invalid");
  await page.waitForLoadState("networkidle");
  const home = page.getByRole("link", { name: "Back to homepage" });
  await expect(home).toHaveAttribute("href", "/main");
  const newTab = context.waitForEvent("page", { timeout: 5000 });
  await home.click({ modifiers: ["Control"] });
  const opened = await newTab;
  await expect(opened).toHaveURL(/\/main$/);
  await opened.close();
  await expect(page.locator("main h1").first()).toContainText("Error 404");
  await home.click();
  await expect(page).toHaveURL(/\/main$/);
  await expect(page.locator("main h1").first()).toContainText("Network summary");
});

test("a recent-blocks API failure is not shown as an empty list", async ({ page }) => {
  await page.goto("/main/blocks");
  await page.waitForLoadState("networkidle");
  await page.route("**/api/blocks?*", route => route.fulfill({ status: 500 }));
  await page.getByRole("navigation").getByRole("link", { name: "Home", exact: true }).first().click();
  await expect(page.locator("main h1").first()).toContainText("Error 500");
});

test("block list sorting and pagination update the displayed rows", async ({ page }) => {
  await page.goto("/main/blocks");
  await page.getByRole("link", { name: "OLDEST" }).click();
  await expect(page).toHaveURL(/\/main\/blocks\/1\/asc$/);
  await expect(page.locator("a[href^=\"/main/block-height/\"]").first()).toHaveText("#1");

  await page.getByRole("link", { name: "»" }).click();
  await expect(page).toHaveURL(/\/main\/blocks\/2\/asc$/);
  await expect(page.locator("a[href^=\"/main/block-height/\"]").first()).toHaveText("#16");

  await page.goBack();
  await expect(page).toHaveURL(/\/main\/blocks\/1\/asc$/);
  await expect(page.locator("a[href^=\"/main/block-height/\"]").first()).toHaveText("#1");
  await page.goForward();
  await expect(page).toHaveURL(/\/main\/blocks\/2\/asc$/);
  await expect(page.locator("a[href^=\"/main/block-height/\"]").first()).toHaveText("#16");
});

test("pagination announces the current page", async ({ page }) => {
  await page.goto("/main/blocks");
  await page.waitForLoadState("networkidle");
  await expect(page.getByRole("button", { name: "1", exact: true })).toHaveAttribute("aria-current", "page");
  await expect(page.getByRole("button", { name: "«", exact: true })).not.toHaveAttribute("aria-current", "page");
  await page.getByRole("link", { name: "2", exact: true }).click();
  await expect(page.getByRole("link", { name: "2", exact: true })).toHaveAttribute("aria-current", "page");
});

test("modified clicks open block sorting and pagination links in a new tab", async ({ page, context }) => {
  await page.goto("/main/blocks");
  await page.waitForLoadState("networkidle");
  for (const [name, expected] of [["Oldest", "/main/blocks/1/asc"], ["2", "/main/blocks/2/desc"]] as const) {
    const newTab = context.waitForEvent("page", { timeout: 5000 });
    await page.getByRole("link", { name, exact: true }).click({ modifiers: ["Control"] });
    const opened = await newTab;
    await opened.waitForLoadState();
    await expect(opened).toHaveURL(new RegExp(`${expected}$`));
    await expect(page).toHaveURL(/\/main\/blocks$/);
    await opened.close();
  }
});

for (const query of [
  "4147832",
  "74a385b907225e5d4739da6cb64cc8582a1f076f77c58c5aa17ce1f351132fd9",
]) {
  test(`block transaction pagination preserves history for ${query.length === 64 ? "hash" : "height"} routes`, async ({ page }) => {
    await page.goto("/main");
    await page.waitForLoadState("networkidle");
    await page.route("**/api/block", async (route) => {
      const body = route.request().postDataJSON();
      const response = await route.fetch({
        postData: JSON.stringify({ ...body, offset: 0 }),
      });
      const result = await response.json();
      const transactions = Array.from({ length: 16 }, (_, index) => ({
        ...result.transactions[0],
        txId: `test-transaction-${index}`,
      }));
      await route.fulfill({
        response,
        json: { ...result, txnCount: transactions.length, transactions: transactions.slice(body.offset, body.offset + body.count) },
      });
    });

    await page.locator("#searchbox").fill(query);
    await page.locator("#searchbox").press("Enter");
    await expect(page.locator("main h2").first()).toHaveText("test-transaction-0");
    await page.getByRole("link", { name: "»" }).click();
    await expect(page).toHaveURL(/\/2\/?$/);
    await expect(page.locator("main h2").first()).toHaveText("test-transaction-15");
    await page.goBack();
    await expect(page.locator("main h2").first()).toHaveText("test-transaction-0");
    await page.goForward();
    await expect(page.locator("main h2").first()).toHaveText("test-transaction-15");
  });
}

test("unconfirmed transaction pagination preserves browser history", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  const transactions = Array.from({ length: 16 }, (_, index) => ({
    txId: `pending-transaction-${index}`,
    inputs: [],
    outputs: [],
    isBasecoin: false,
    isCoinStake: false,
    isZerocoinMint: false,
    isZerocoinSpend: false,
  }));
  await page.route("**/api/unconfirmedtransactions?*", async (route) => {
    const url = new URL(route.request().url());
    const offset = Number(url.searchParams.get("offset"));
    const count = Number(url.searchParams.get("count"));
    await route.fulfill({ json: { txnCount: transactions.length, transactions: transactions.slice(offset, offset + count) } });
  });

  await page.getByRole("link", { name: "Unconfirmed transactions" }).click();
  await expect(page.locator("main h2").first()).toHaveText("pending-transaction-0");
  await page.getByRole("link", { name: "»" }).click();
  await expect(page).toHaveURL(/\/2\/?$/);
  await expect(page.locator("main h2").first()).toHaveText("pending-transaction-15");
  await page.goBack();
  await expect(page.locator("main h2").first()).toHaveText("pending-transaction-0");
  await page.goForward();
  await expect(page.locator("main h2").first()).toHaveText("pending-transaction-15");
});

test("search submits once and opens a block by height", async ({ page }) => {
  let searchRequests = 0;
  page.on("request", (request) => {
    if (request.url().endsWith("/api/search") && request.method() === "POST")
      searchRequests++;
  });

  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  await page.locator("#searchbox").fill("  4147822  ");
  await page.getByRole("button", { name: "Search" }).click();
  await expect(page).toHaveURL(/\/main\/block-height\/4147822$/);
  await expect(page.locator("main h1").first()).toContainText("#4147822");
  expect(searchRequests).toBe(1);
  await page.goBack();
  await expect(page).toHaveURL(/\/main$/);
  await expect(page.locator("main h1").first()).toContainText("Network summary");
});

test("search reports a backend failure and allows retry", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  await page.route("**/api/search", route => route.fulfill({ status: 500 }));
  await page.locator("#searchbox").fill("4147822");
  await page.locator("#searchbox").press("Enter");
  await expect(page.getByRole("alert")).toContainText("Search is unavailable");
  await expect(page).toHaveURL(/\/main$/);

  await page.unroute("**/api/search");
  await page.locator("#searchbox").press("Enter");
  await expect(page).toHaveURL(/\/main\/block-height\/4147822$/);
  await expect(page.getByRole("alert")).toHaveCount(0);
});

test("a delayed search response cannot override a newer search", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  let releaseFirst = () => {};
  let markFirstSeen = () => {};
  let markFirstReturned = () => {};
  const firstSeen = new Promise<void>(resolve => markFirstSeen = resolve);
  const firstReturned = new Promise<void>(resolve => markFirstReturned = resolve);
  const firstGate = new Promise<void>(resolve => releaseFirst = resolve);
  await page.route("**/api/search", async (route) => {
    const { query } = route.request().postDataJSON();
    if (query === "4147822") {
      markFirstSeen();
      await firstGate;
    }
    await route.fulfill({ json: { found: true, query, type: 1 } });
    if (query === "4147822")
      markFirstReturned();
  });
  await page.locator("#searchbox").fill("4147822");
  await page.locator("#searchbox").press("Enter");
  await firstSeen;
  await page.locator("#searchbox").fill("4147832");
  await page.locator("#searchbox").press("Enter");
  await expect(page).toHaveURL(/\/main\/block-height\/4147832$/);
  await expect(page.locator("main h1").first()).toContainText("#4147832");
  releaseFirst();
  await firstReturned;
  await page.waitForTimeout(300);
  await expect(page).toHaveURL(/\/main\/block-height\/4147832$/);
});

test("a mismatched search response reports an error instead of opening the wrong result", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  await page.route("**/api/search", route => route.fulfill({
    json: { found: true, query: "4147832", type: 1 },
  }));
  await page.locator("#searchbox").fill("4147822");
  await page.locator("#searchbox").press("Enter");
  await expect(page.getByRole("alert")).toContainText("Search is unavailable");
  await expect(page).toHaveURL(/\/main$/);
});

for (const [kind, query] of [
  ["tx", "26f752f9f90def452b68a5f204c422a401b986d033e443c3d38e6e5228ea2eef"],
  ["address", "bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522"],
  ["block", "4147832"],
  ["block", "74a385b907225e5d4739da6cb64cc8582a1f076f77c58c5aa17ce1f351132fd9"],
] as const) {
  test(`${kind} service failures for ${query} do not appear as missing data`, async ({ page }) => {
    await page.goto("/main");
    await page.waitForLoadState("networkidle");
    await page.route(`**/api/${kind}`, route => route.fulfill({ status: 500 }));
    await page.locator("#searchbox").fill(query);
    await page.locator("#searchbox").press("Enter");
    await expect(page.locator("main h1").first()).toContainText("Error 500");
    await expect(page).not.toHaveURL(/\/search\/notfound$/);
    await page.getByRole("link", { name: "Back to homepage" }).click();
    await expect(page).toHaveURL(/\/main$/);
    await expect(page.locator("main h1").first()).toContainText("Network summary");
  });
}

for (const [api, link] of [
  ["blocks", "Blocks"],
  ["txstats", "Transaction stats"],
  ["unconfirmedtransactions", "Unconfirmed transactions"],
] as const) {
  test(`${link} does not show empty results when its service fails`, async ({ page }) => {
    await page.goto("/main");
    await page.waitForLoadState("networkidle");
    await page.route(`**/api/${api}*`, route => route.fulfill({ status: 500 }));
    await page.getByRole("link", { name: link, exact: true }).click();
    await expect(page.locator("main h1").first()).toContainText("Error 500");
    await page.getByRole("link", { name: "Back to homepage" }).click();
    await expect(page).toHaveURL(/\/main$/);
  });
}

test("address balance errors are retryable and pending scans resume polling", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  let calls = 0;
  const forceScans: boolean[] = [];
  await page.route("**/api/address", async (route) => {
    calls++;
    forceScans.push(route.request().postDataJSON().forceScanAmount);
    if (calls === 2) {
      await route.fulfill({ status: 500 });
      return;
    }
    await route.fulfill({
      json: {
        fetched: true,
        address: { isvalid: true, isstealthaddress: false },
        amountFetched: calls >= 4,
        amount: 12.5,
        version: null,
        hash: null,
        scriptHash: null,
      },
    });
  });
  await page.locator("#searchbox").fill("bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522");
  await page.locator("#searchbox").press("Enter");
  await expect(page.getByRole("alert")).toContainText("Unable to load balance");
  await page.getByRole("button", { name: "Retry" }).click();
  await expect(page.getByText("12.5 veil")).toBeVisible();
  expect(calls).toBe(4);
  expect(forceScans).toEqual([false, false, true, false]);
});

test("address balance polling stops after leaving the page", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  let calls = 0;
  await page.route("**/api/address", async (route) => {
    calls++;
    await route.fulfill({
      json: {
        fetched: true,
        address: { isvalid: true, isstealthaddress: false },
        amountFetched: false,
        amount: 0,
        version: null,
        hash: null,
        scriptHash: null,
      },
    });
  });
  await page.locator("#searchbox").fill("bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522");
  await page.locator("#searchbox").press("Enter");
  await expect.poll(() => calls).toBeGreaterThanOrEqual(2);
  await page.getByRole("link", { name: "Home", exact: true }).click();
  await expect(page).toHaveURL(/\/main$/);
  await expect(page.locator("main h1").first()).toContainText("Network summary");
  const callsAfterNavigation = calls;
  await page.waitForTimeout(1100);
  expect(calls).toBe(callsAfterNavigation);
});

test("address copy failures are reported", async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, "clipboard", {
      value: { writeText: async () => { throw new Error("Clipboard unavailable"); } },
    });
  });
  await page.goto("/main/address/bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522");
  await page.waitForLoadState("networkidle");
  await page.getByTitle("Copy address").click();
  await expect(page.getByText("Unable to copy address")).toBeVisible();
});

test("address details display the script-address flag", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  await page.route("**/api/address", route => route.fulfill({
    json: {
      fetched: true,
      address: { isvalid: true, isstealthaddress: true, isscript: true },
      amountFetched: false,
      amount: 0,
      version: null,
      hash: null,
      scriptHash: null,
    },
  }));
  await page.locator("#searchbox").fill("bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522");
  await page.locator("#searchbox").press("Enter");
  const scriptFlag = page.getByText("Is Script?", { exact: true }).locator("..");
  await expect(scriptFlag.locator("[title=\"Yes\"]")).toBeVisible();
});

test("transaction, address, unconfirmed, and not-found pages render", async ({ page }) => {
  await page.goto("/main/tx/26f752f9f90def452b68a5f204c422a401b986d033e443c3d38e6e5228ea2eef");
  await expect(page.locator("main h1").first()).toContainText("26f752f9f90def452b68a5f204c422a401b986d033e443c3d38e6e5228ea2eef");

  await page.goto("/main/address/bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522");
  await expect(page.locator("main h1").first()).toContainText("bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522");

  await page.goto("/main/unconfirmed-tx");
  await expect(page.locator("main h1").first()).toContainText("Unconfirmed transactions");

  await page.goto("/main/search/notfound");
  await expect(page.locator("main h1").first()).toContainText("Not found");
});

test("transaction charts avoid excessive tick generation", async ({ page }) => {
  const tickWarnings: string[] = [];
  page.on("console", (message) => {
    if (message.type() === "warning" && message.text().includes("would result generating up to"))
      tickWarnings.push(message.text());
  });

  await page.goto("/main/tx-stats");
  await expect(page.locator("canvas")).toHaveCount(8);
  await expect(page.getByRole("img", { name: "Transactions, 24hr", exact: true })).toBeVisible();
  expect(tickWarnings).toEqual([]);
});

test("transaction chart tick labels distinguish nearby large values", async ({ page }) => {
  const labels = new Set<string>();
  page.on("console", (message) => {
    if (message.text().startsWith("chart-tick:"))
      labels.add(message.text());
  });
  await page.addInitScript(() => {
    const fillText = CanvasRenderingContext2D.prototype.fillText;
    CanvasRenderingContext2D.prototype.fillText = function (text, x, y, maxWidth) {
      if (/^7[.,]/.test(String(text)))
        console.info(`chart-tick:${text}`);
      if (maxWidth === undefined)
        fillText.call(this, text, x, y);
      else
        fillText.call(this, text, x, y, maxWidth);
    };
  });
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  const entry = {
    labels: [],
    txCounts: [{ x: 1, y: 7774500 }, { x: 10, y: 7775000 }],
    txRates: [{ x: 1, y: 0.02 }, { x: 10, y: 0.03 }],
  };
  await page.route("**/api/txstats", route => route.fulfill({
    json: { txStats: { day: entry, week: entry, month: entry, overall: entry } },
  }));
  await page.getByRole("link", { name: "Transaction stats", exact: true }).click();
  await expect(page.locator("canvas")).toHaveCount(8);
  await expect.poll(() => labels.size).toBeGreaterThan(2);
});

test("chart text follows the selected theme", async ({ page }) => {
  const colors: string[] = [];
  page.on("console", (message) => {
    if (message.text().startsWith("chart-title-color:"))
      colors.push(message.text());
  });
  await page.addInitScript(() => {
    const fillText = CanvasRenderingContext2D.prototype.fillText;
    CanvasRenderingContext2D.prototype.fillText = function (text, x, y, maxWidth) {
      if (text === "Transactions, 24hr")
        console.info(`chart-title-color:${this.fillStyle}`);
      if (maxWidth === undefined)
        fillText.call(this, text, x, y);
      else
        fillText.call(this, text, x, y, maxWidth);
    };
  });
  await page.emulateMedia({ colorScheme: "light" });
  await page.goto("/main/tx-stats");
  await page.waitForLoadState("networkidle");
  await expect(page.locator("canvas")).toHaveCount(8);
  await page.getByRole("switch", { name: "Dark mode" }).check();
  await expect.poll(() => colors).toContain("chart-title-color:#d1d5db");
});

test("mobile navigation menu exposes primary routes", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/main");
  await page.waitForLoadState("networkidle");

  const menuButton = page.getByRole("button", { name: "Open menu" });
  await expect(menuButton).toBeVisible();
  await expect(menuButton).toHaveAttribute("aria-expanded", "false");
  await menuButton.click();
  await expect(page.getByRole("button", { name: "Close menu" })).toHaveAttribute("aria-expanded", "true");
  await expect(page.getByRole("link", { name: "Blocks", exact: true })).toBeVisible();
  await page.getByRole("button", { name: "Close menu" }).click();
  await expect(menuButton).toHaveAttribute("aria-expanded", "false");
});

test("keyboard focus remains visible on search and mobile navigation", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  await page.keyboard.press("Tab");
  for (const control of [
    page.getByRole("button", { name: "Open menu" }),
    page.getByRole("button", { name: "Search", exact: true }),
    page.getByRole("textbox", { name: "Search by address, transaction, block height or block hash" }),
  ]) {
    await control.focus();
    await expect(control).toBeFocused();
    const style = await control.evaluate((element) => {
      const { outlineStyle, outlineColor, boxShadow } = getComputedStyle(element);
      return { outlineStyle, outlineColor, boxShadow };
    });
    expect((style.outlineStyle !== "none" && style.outlineColor !== "rgba(0, 0, 0, 0)") || style.boxShadow !== "none").toBe(true);
  }
});

test("the navigation highlights the current section", async ({ page }) => {
  const routeWarnings: string[] = [];
  page.on("console", (message) => {
    if (message.type() === "warning" && message.text().includes("No match found for location"))
      routeWarnings.push(message.text());
  });
  for (const [path, name] of [
    ["/main", "Home"],
    ["/main/blocks/2/desc", "Blocks"],
    ["/main/block-height/4147822", "Blocks"],
    ["/main/tx-stats", "Transaction stats"],
    ["/main/unconfirmed-tx", "Unconfirmed transactions"],
    ["/ru/main/blocks", "Блоки"],
  ] as const) {
    await page.goto(path);
    await page.waitForLoadState("networkidle");
    const active = page.locator("header nav:visible").getByRole("link", { name, exact: true });
    await expect(active).toHaveClass(/(?:^|\s)underline(?:\s|$)/);
  }
  expect(routeWarnings).toEqual([]);
});

test("the header logo and language flags load successfully", async ({ page }) => {
  await page.goto("/main");
  const images = page.locator("header img");
  await expect(images.first()).toBeVisible();
  await expect.poll(() => images.evaluateAll(elements =>
    elements.every(image => image instanceof HTMLImageElement && image.complete && image.naturalWidth > 0),
  )).toBe(true);
});

test("theme selection persists after reload", async ({ page }) => {
  await page.emulateMedia({ colorScheme: "light" });
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  const darkMode = page.getByRole("switch", { name: "Dark mode" });
  await darkMode.check();
  await expect(page.locator("#clfix")).toHaveClass(/dark/);
  await page.reload();
  await expect(darkMode).toBeChecked();
  await expect(page.locator("#clfix")).toHaveClass(/dark/);
});

test("the system dark preference applies on a first visit", async ({ page }) => {
  await page.emulateMedia({ colorScheme: "dark" });
  await page.goto("/main");
  await expect(page.getByRole("switch", { name: "Dark mode" })).toBeChecked();
  await expect(page.locator("#clfix")).toHaveClass(/dark/);
});

test("mobile block rows can be expanded and collapsed", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  const row = page.locator("main div[id^=\"block-\"]").first();
  const expand = row.getByRole("button", { name: "Expand" });
  await expect(expand).toHaveAttribute("aria-expanded", "false");
  await expect(row.getByText("Weight (wu)")).not.toBeVisible();
  await expand.click();
  await expect(row.getByText("Weight (wu)")).toBeVisible();
  const collapse = row.getByRole("button", { name: "Collapse" });
  await expect(collapse).toHaveAttribute("aria-expanded", "true");
  await collapse.click();
  await expect(expand).toHaveAttribute("aria-expanded", "false");
  await expect(row.getByText("Weight (wu)")).not.toBeVisible();
});

test("language selection is keyboard accessible", async ({ page }) => {
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  await page.getByRole("button", { name: "English", exact: true }).focus();
  await page.keyboard.press("Tab");
  const russian = page.getByRole("link", { name: /Русский/ });
  await expect(russian).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page).toHaveURL(/\/ru\/main$/);
  await expect(page.locator("main h1").first()).toContainText("Сводка сети", { ignoreCase: true });
});

test("mobile language selection closes the navigation menu", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/main");
  await page.waitForLoadState("networkidle");
  await page.getByRole("button", { name: "Open menu" }).click();
  const language = page.getByRole("button", { name: "English", exact: true });
  await expect(language).toHaveAttribute("aria-expanded", "false");
  await language.click();
  await expect(language).toHaveAttribute("aria-expanded", "true");
  await page.getByRole("link", { name: /Русский/ }).click();
  await expect(page).toHaveURL(/\/ru\/main$/);
  await expect(page.getByRole("link", { name: "Блоки", exact: true })).not.toBeVisible();
});

for (const [code, name, heading] of [
  ["es", "Español", "Resumen de la red"],
  ["fr", "Français", "Résumé du réseau"],
  ["de", "Deutsch", "Netzwerkübersicht"],
  ["pt", "Português", "Resumo da rede"],
  ["zh", "简体中文", "网络概览"],
  ["ja", "日本語", "ネットワーク概要"],
] as const) {
  test(`switches to ${name} and retains the language after reload`, async ({ page }) => {
    await page.goto("/main");
    await page.getByRole("button", { name: "English", exact: true }).focus();
    await page.getByRole("link", { name, exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/${code}/main$`));
    await expect(page.locator("main h1").first()).toHaveText(heading, { ignoreCase: true });
    await page.reload();
    await expect(page.locator("main h1").first()).toHaveText(heading, { ignoreCase: true });
    await expect(page.locator("html")).toHaveAttribute("lang", new RegExp(`^${code}`, "i"));
  });
}

test("the mobile language menu fits its final option without overlapping content", async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 800 });
  await page.goto("/main");
  await page.getByRole("button", { name: "Open menu" }).click();
  await page.getByRole("button", { name: "English", exact: true }).click();
  const japanese = page.locator("#mobile-locales").getByRole("link", { name: "日本語", exact: true });
  await expect(japanese).toBeVisible();
  await expect.poll(async () => {
    const option = await japanese.boundingBox();
    const main = await page.locator("main").boundingBox();
    return !!option && !!main && option.y + option.height <= main.y;
  }).toBe(true);
  await japanese.click();
  await expect(page).toHaveURL(/\/ja\/main$/);
  await expect(page.locator("main h1").first()).toHaveText("ネットワーク概要");
});

test("main pages fit narrow and desktop viewports", async ({ page }) => {
  test.setTimeout(90000);
  for (const width of [320, 390, 768, 1280]) {
    await page.setViewportSize({ width, height: 800 });
    for (const route of [
      "/main",
      "/main/blocks",
      "/main/block-height/4147822",
      "/main/tx/26f752f9f90def452b68a5f204c422a401b986d033e443c3d38e6e5228ea2eef",
      "/main/address/bv1qxq5u2gnhzd6ju4zdnwmx279kjk9rzzdrjjl522",
      "/main/unconfirmed-tx",
      "/main/tx-stats",
      "/main/search/notfound",
    ]) {
      await page.goto(route);
      await expect(page.locator("main h1").first()).toBeVisible();
      const { clientWidth, scrollWidth } = await page.evaluate(() => ({
        clientWidth: document.documentElement.clientWidth,
        scrollWidth: document.documentElement.scrollWidth,
      }));
      expect(scrollWidth, `${route} at ${width}px`).toBeLessThanOrEqual(clientWidth);
    }
  }
});

test("main pages hydrate without mismatched server-rendered content", async ({ page }) => {
  const mismatches: string[] = [];
  page.on("console", (message) => {
    if (/hydration (?:node |text |children |class |style |attribute )?mismatch/i.test(message.text()))
      mismatches.push(message.text());
  });
  for (const route of ["/main", "/main/blocks", "/main/block-height/4147822", "/main/tx-stats"]) {
    await page.goto(route);
    await page.waitForLoadState("networkidle");
  }
  expect(mismatches).toEqual([]);
});