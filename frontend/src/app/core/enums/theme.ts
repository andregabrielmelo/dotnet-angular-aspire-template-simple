/**
 * The app's color themes (ADR 030). A value is what's kept in `localStorage['apptemplate.theme']`,
 * which public/theme-init.js reads too, so the values never change.
 */
export const Theme = {
  Light: 'light',
  Dark: 'dark',
} as const;

export type Theme = (typeof Theme)[keyof typeof Theme];

const themes: readonly unknown[] = Object.values(Theme);

/** Whether a stored value is a known theme. */
export function isTheme(value: unknown): value is Theme {
  return themes.includes(value);
}
