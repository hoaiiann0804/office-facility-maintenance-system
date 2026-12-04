import { describe, expect, it } from "vitest";
import { DEMO_PERSONAS } from "./demo-accounts";

describe("public demo personas", () => {
  it("offers the four fixed business roles, including Admin", () => {
    // Danh sách frontend phải khớp các persona cố định mà DemoSessionHandler cho phép.
    expect(DEMO_PERSONAS.map((persona) => persona.role)).toEqual([
      "Admin",
      "Manager",
      "Technician",
      "Staff",
    ]);
  });
});
