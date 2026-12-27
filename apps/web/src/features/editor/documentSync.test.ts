import { expect, it, vi } from "vitest";
import { DocumentSync, type InitialSync } from "./documentSync";

const state: InitialSync = {
  snapshot: "AQ==",
  updates: ["Ag=="],
  latestSeq: 2,
  effectiveRole: "Editor",
  displayName: "Ahmed",
};

function setup() {
  const apply = vi.fn();
  const send = vi.fn().mockResolvedValue(undefined);
  const session = new DocumentSync("doc1", { apply, send });
  return { session, apply, send };
}

it("replays snapshot, stored edits and edits that arrived during join", () => {
  const { session, apply } = setup();
  expect(session.canEdit).toBe(false);
  session.receiveUpdate("Aw==");
  session.initialize(state);
  session.receiveUpdate("BA==");
  expect(apply.mock.calls).toEqual(
    [1, 2, 3, 4].map((n) => [Uint8Array.of(n), "remote"]),
  );
});

it("relays binary edits to a second session without echoing them back", async () => {
  const alice = setup();
  const bob = setup();
  const empty = { ...state, snapshot: null, updates: [], latestSeq: 0 };
  alice.session.initialize(empty);
  bob.session.initialize({ ...empty, effectiveRole: "Owner" });
  alice.send.mockImplementation(async (_id: string, data: string) =>
    bob.session.receiveUpdate(data),
  );
  const bytes = Uint8Array.of(0, 128, 255);
  await alice.session.forwardUpdate(bytes, null);
  expect(alice.send).toHaveBeenCalledWith("doc1", "AID/");
  expect(bob.apply).toHaveBeenCalledWith(bytes, "remote");
  const [received, origin] = bob.apply.mock.calls[0];
  await bob.session.forwardUpdate(received, origin);
  expect(bob.send).not.toHaveBeenCalled();
});

it("preserves a live downgrade during join while still receiving edits", async () => {
  const { session, apply, send } = setup();
  session.accessChanged("Viewer");
  session.initialize(state);
  session.receiveUpdate("Aw==");
  expect(apply).toHaveBeenCalledTimes(3);
  await expect(session.forwardUpdate(Uint8Array.of(1), null)).rejects.toThrow(
    "not editable",
  );
  expect(send).not.toHaveBeenCalled();
});

it("ignores late events after revocation", () => {
  const { session, apply } = setup();
  session.receiveUpdate("Aw==");
  session.accessChanged("None");
  session.initialize(state);
  session.accessChanged("Owner");
  session.receiveUpdate("BA==");
  expect(session.canEdit).toBe(false);
  expect(apply).not.toHaveBeenCalled();
});

it("stops editing when decoding fails", () => {
  const { session } = setup();
  session.initialize(state);
  expect(() => session.receiveUpdate("!")).toThrow();
  expect(session.canEdit).toBe(false);
});

it("blocks oversized updates and propagates hub errors", async () => {
  const { session, send } = setup();
  session.initialize(state);
  await expect(
    session.forwardUpdate(new Uint8Array(262145), null),
  ).rejects.toThrow(RangeError);
  expect(send).not.toHaveBeenCalled();
  send.mockRejectedValueOnce(new Error("Forbidden"));
  await expect(session.forwardUpdate(Uint8Array.of(1), null)).rejects.toThrow(
    "Forbidden",
  );
});
