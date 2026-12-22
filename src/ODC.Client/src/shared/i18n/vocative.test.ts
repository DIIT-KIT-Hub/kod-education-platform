import { describe, expect, it } from "vitest";
import { addressName } from "./vocative";

describe("addressName", () => {
    it.each([
        ["Олександр", "Олександре"],
        ["Тарас", "Тарасе"],
        ["Андрій", "Андрію"],
        ["Дмитро", "Дмитре"],
        ["Микола", "Миколо"],
        ["Олена", "Олено"],
        ["Марія", "Маріє"],
        ["Лілія", "Ліліє"],
        ["Ігор", "Ігорю"],
        ["Олег", "Олеже"],
        ["Ілля", "Ілле"],
        ["Дар’я", "Дар'є"],
    ])("addresses %s as %s", (name, expected) => {
        expect(addressName(name, "uk")).toBe(expected);
    });

    it("guesses no form of a name it does not know", () => {
        expect(addressName("Системний", "uk")).toBeNull();
        expect(addressName("John", "uk")).toBeNull();
        expect(addressName(" ", "en")).toBeNull();
    });

    it("keeps the name as it is in English", () => {
        expect(addressName("Олена", "en")).toBe("Олена");
        expect(addressName("John", "en")).toBe("John");
    });
});
