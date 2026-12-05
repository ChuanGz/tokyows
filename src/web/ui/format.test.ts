import { describe, expect, it } from "vitest";
import { compact, duration, humanize, timeAgo, usd } from "./format";

describe("format", () => {
  it("turns enum and key names into words", () => {
    expect(humanize("AwaitingCompletionConfirmation")).toBe("Awaiting completion confirmation");
    expect(humanize("design-approval")).toBe("Design approval");
  });

  it("shows how long ago something happened", () => {
    const now = new Date("2026-12-02T12:00:00Z");
    expect(timeAgo("2026-12-02T11:59:50Z", now)).toBe("just now");
    expect(timeAgo("2026-12-02T11:45:00Z", now)).toBe("15 min ago");
    expect(timeAgo("2026-12-02T09:00:00Z", now)).toBe("3 h ago");
  });

  it("shortens large numbers and durations", () => {
    expect(compact(950)).toBe("950");
    expect(compact(1234)).toBe("1.2k");
    expect(compact(2_500_000)).toBe("2.5M");
    expect(duration(75_000)).toBe("1 min 15 s");
  });

  it("marks partial cost as a lower bound and missing cost as not reported", () => {
    expect(usd(0.0421)).toBe("$0.0421");
    expect(usd(3.5, true)).toBe("≥ $3.50");
    expect(usd(null)).toBe("not reported");
  });
});
