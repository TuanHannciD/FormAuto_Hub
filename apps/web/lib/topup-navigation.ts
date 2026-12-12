export const topupPath = "/dashboard/top-up";
export const topupHistoryId = "lich-su-nap";
export const topupHistoryPath = `${topupPath}#${topupHistoryId}`;

export function getTopupLoginIntent(pathname: string, hash: string) {
  if (pathname !== topupPath) return null;
  return hash === `#${topupHistoryId}` ? "top-up-history" : "top-up";
}

export function getTopupLoginDestination(intent: string | null) {
  if (intent === "top-up-history") return topupHistoryPath;
  if (intent === "top-up") return topupPath;
  return null;
}
