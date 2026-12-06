export const operatorTokenKey = "tokyows.operatorToken";

export function writeHeaders(): Record<string, string> {
  const headers: Record<string, string> = { "Content-Type": "application/json", Accept: "application/json" };
  const token = localStorage.getItem(operatorTokenKey);
  if (token) {
    headers["X-TokyoWS-Operator-Token"] = token;
  }
  return headers;
}
