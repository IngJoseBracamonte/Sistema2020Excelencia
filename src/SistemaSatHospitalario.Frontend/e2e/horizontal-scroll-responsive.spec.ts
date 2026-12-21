import { test, expect } from '@playwright/test';

const VIEWPORTS = [
  { name: 'Desktop', width: 1920, height: 1080 },
  { name: 'Laptop', width: 1366, height: 768 },
  { name: 'Tablet', width: 1024, height: 768 },
  { name: 'Mobile', width: 390, height: 844 },
];

for (const vp of VIEWPORTS) {
  test(`Configuración Maestra permite desplazamiento horizontal sin overflow global (${vp.name} ${vp.width}x${vp.height})`, async ({ page }) => {
    await page.setViewportSize({ width: vp.width, height: vp.height });
    await page.goto('/admin/settings');

    const hasGlobalOverflow = await page.evaluate(() => {
      return document.documentElement.scrollWidth > document.documentElement.clientWidth + 2;
    });
    expect(hasGlobalOverflow).toBeFalsy();

    const leftBtn = page.getByTestId('tabs-scroll-left');
    const rightBtn = page.getByTestId('tabs-scroll-right');
    await expect(leftBtn).toBeVisible();
    await expect(rightBtn).toBeVisible();
  });
}
