"""Sea Level Agreement pacing model.

Runs the same equations as the game's host simulation (Assets/SLA/Scripts/Runtime/Sim/HarbourSim.cs) against a scripted
crew, from Assets/SLA/Resources/SLA/tuning.json, and prints the beat timeline plus a per-30 s table. Use it to tune
before playing: change tuning.json, run, read the beats.

    py -3.11 Tools/pacing.py [--crew solo|duo] [--table] [--json out.json]

The crew script is deliberately human-paced (reaction and walking delays); it is a pacing probe, not a bot that
plays the game. Keep the equations here in step with HarbourSim.cs (the step() function mirrors HarbourSim.Step).
"""
import argparse
import json
import math
import os

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
TUNING = os.path.join(ROOT, "Assets", "SLA", "Resources", "SLA", "tuning.json")


def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


class Basin:
    """Drop (m below the start level) <-> litres removed, from the area table (piecewise-linear area)."""

    def __init__(self, table):
        self.t = table

    def area(self, d):
        t = self.t
        if d <= t[0][0]:
            return t[0][1]
        for (d0, a0), (d1, a1) in zip(t, t[1:]):
            if d <= d1:
                return a0 + (a1 - a0) * (d - d0) / (d1 - d0)
        return t[-1][1]

    def litres_to_drop(self, litres):
        # integrate area in 1 cm steps (the game uses the same 1 cm integration, cached)
        d, v = 0.0, 0.0
        while True:
            dv = self.area(d + 0.005) * 0.01 * 1000.0
            if v + dv >= litres:
                return d + 0.01 * (litres - v) / dv
            v += dv
            d += 0.01


class Sim:
    def __init__(self, T):
        self.T = T
        self.basin = Basin(T["basin"])
        self.t = 0.0
        self.litres = 0.0
        self.drop = 0.0
        self.money = T["startMoney"]
        self.primed = False
        self.air_t = 0.0
        self.intake = "deck"      # deck | bracket | low | held | float
        self.held_y = None
        self.heavy = False
        self.racks = [dict(temp=T["rackAmbientC"], load=1.0, tripped=False)]
        self.contract = None
        self.progress = 0.0
        self.rush_left = 0.0
        self.oc = False
        self.cooling = 0.0
        self.used = 0.0
        self.compute = 0.0
        self.flow_factor = 0.0
        self.sputter = False
        self.dogs = 0
        self.earned = 0
        self.failed = 0

    @property
    def sea(self):
        return self.T["startSeaLevel"] - self.drop

    def inlet_y(self):
        T = self.T
        if self.intake == "bracket":
            return T["startSeaLevel"] - T["bracketInletDepth"] - min(self.drop, T["pontoonFreeDrop"])
        if self.intake == "low":
            return T["lowBracketInletY"]
        if self.intake == "float":
            return self.sea - T["floatInletDepth"]
        if self.intake == "held":
            return self.held_y
        return 10.0   # on the deck: in the air

    def step(self, dt):
        T = self.T
        s = self.sea - self.inlet_y()   # submersion of the inlet below the mean (wave-free) surface
        # pump curve: full flow down to submersionFull, then a steep-shouldered fall to zero at submersionLoss, so a
        # starving intake keeps draining until it breaks the surface (a linear curve stabilises just above it)
        x = min(1.0, max(0.0, (s - T["submersionLoss"]) / (T["submersionFull"] - T["submersionLoss"])))
        self.flow_factor = x ** T["flowCurveExponent"]
        self.sputter = s < T["submersionAir"] and self.primed and self.intake != "deck"
        if self.intake == "float":
            self.primed = True        # the foot valve and auto-primer
        elif self.primed and s < T["submersionLoss"]:
            self.air_t += dt
            if self.air_t >= T["airLossSeconds"]:
                self.primed = False
        else:
            self.air_t = 0.0
        rated = T["pumpStarterRated"] + (T["pumpHeavyRated"] if self.heavy else 0.0)
        self.cooling = rated * self.flow_factor * (1.0 if self.primed else 0.0)

        running = self.contract is not None
        heats = []
        for r in self.racks:
            on = running and not r["tripped"]
            h = (T["rackOcHeat"] if self.oc else T["rackHeat"]) * r["load"] if on else 0.0
            heats.append(h)
        H = sum(heats)
        self.used = min(H, self.cooling)
        compute = 0.0
        for r, h in zip(self.racks, heats):
            share = self.cooling * h / H if H > 1e-6 else 0.0
            deficit = max(0.0, h - share) / h if h > 1e-6 else 0.0
            target = T["rackAmbientC"] + (T["rackLoadC"] * h / T["rackHeat"] + T["rackDeficitC"] * deficit if h > 0 else 0.0)
            r["temp"] += (target - r["temp"]) * min(1.0, dt / T["rackTauSeconds"])
            if r["temp"] >= T["rackTripC"]:
                r["tripped"] = True
            if r["tripped"] and r["temp"] <= T["rackResumeC"]:
                r["tripped"] = False
            if r["temp"] <= T["rackThrottleC"]:
                r["load"] = 1.0
            else:
                k = min(1.0, (r["temp"] - T["rackThrottleC"]) / (T["rackThrottleFullC"] - T["rackThrottleC"]))
                r["load"] = 1.0 + (T["rackThrottleFloor"] - 1.0) * k
            if running and not r["tripped"]:
                compute += (T["rackOcCompute"] if self.oc else T["rackCompute"]) * r["load"]
        self.compute = compute

        self.litres += self.used * T["litresPerCooling"] * dt
        self.drop = self.basin.litres_to_drop(self.litres)
        self.t += dt   # (before the contract returns: the clock advanced not at all on a payout step, 2026-12-02)

        if self.contract:
            self.progress += compute * dt
            if self.contract["rush"] > 0:
                self.rush_left -= dt
            if self.progress >= self.contract["work"]:
                self.money += self.contract["pay"]
                self.earned += self.contract["pay"]
                self.dogs += self.contract["dogs"]
                done = self.contract
                self.contract = None
                self.oc = False
                return ("paid", done)
            if self.contract["rush"] > 0 and self.rush_left <= 0:
                done = self.contract
                self.contract = None
                self.oc = False
                self.failed += 1
                return ("failed", done)
        return None

    def accept(self, c):
        self.contract = c
        self.progress = 0.0
        self.oc = c["oc"]
        self.rush_left = c["rush"]


def run(crew="solo", table=False, trace=None):
    T = json.load(open(TUNING, encoding="utf-8"))
    S = Sim(T)
    step_i = 0
    acts = []      # (step index, verb, arg): replayed by the game's sim parity test (-slaTest=sim)
    states = []

    def act(verb, arg=""):
        acts.append((step_i, verb, arg))
    C = {c["id"]: c for c in T["contracts"]}
    shop = {s["id"]: s for s in T["shop"]}
    dt = 0.1
    beats = []
    rows = []

    def beat(msg):
        beats.append((S.t, S.drop, S.money, msg))

    # crew script state
    todo_at = {"intake": 25.0, "prime": 38.0, "first": 55.0}
    next_contract_at = None
    noticed_at = None
    fix_done_at = None
    float_deploy_at = None
    boat_done_at = None
    caught = False
    last_row = -30.0
    first_visible = False
    react = 22.0 if crew == "solo" else 14.0
    fix = 50.0 if crew == "solo" else 35.0
    standard = ["dog200", "beach300", "skate250", "formal450"]
    si = 0
    tier = 0
    final_done = False

    while S.t < 20 * 60 and not (final_done and S.t > (final_done + 30)):
        # --- the crew ---
        if S.intake == "deck" and S.t >= todo_at["intake"]:
            S.intake = "bracket"
            act("intake", "bracket")
            beat("intake latched on the pontoon bracket")
        if not S.primed and S.intake == "bracket" and S.t >= todo_at["prime"] and noticed_at is None:
            S.primed = True
            act("prime")
            beat("pump primed by hand (primer lever, 1.6 s hold)")
        if S.contract is None and S.t >= todo_at["first"] and next_contract_at is None and not final_done:
            next_contract_at = S.t
        if next_contract_at is not None and S.t >= next_contract_at and S.contract is None:
            if S.heavy and len(S.racks) >= 2:
                S.accept(C["final"])
                act("accept", "final")
                beat("accepted THE BIG ONE (rush, overclocked)")
            elif len(S.racks) >= 2 and S.intake == "float" and not any(b[3].startswith("accepted RUSH") for b in beats):
                S.accept(C["rush600"])
                act("accept", "rush600")
                beat("accepted RUSH x600 (overclocked)")
            else:
                pick = standard[si % len(standard)] if tier >= 1 else standard[si % 3]
                S.accept(C[pick])
                act("accept", pick)
                si += 1
                beat(f"accepted {C[pick]['title']}")
            next_contract_at = None
        # the fixed intake failing: someone notices, then fixes it (solo: unspool + latch on the low bracket)
        if S.intake in ("bracket",) and (S.sputter or not S.primed) and S.contract is not None and noticed_at is None:
            noticed_at = S.t
            beat("FIRST INTAKE FAILURE: inlet sucking air (pitch change, hose shudder, temp climbing)")
        if noticed_at is not None and fix_done_at is None and S.t >= noticed_at + react:
            fix_done_at = S.t + fix
            beat("crew reacts: paying out hose, heading for the low bracket" if crew == "solo" else
                 "crew reacts: one holds the head under, one pays out line")
        if fix_done_at is not None and S.t >= fix_done_at and S.intake == "bracket":
            if crew == "solo":
                S.intake = "low"
            else:
                S.intake = "held"
                S.held_y = S.sea - 0.9
            act("intake", S.intake + ("" if S.held_y is None else f" {S.held_y!r}"))
            fix_done_at = S.t + 6.0
            beat("intake relocated (" + S.intake + "), re-priming")
        if fix_done_at is not None and S.intake in ("low", "held") and not S.primed and S.t >= fix_done_at:
            S.primed = True
            act("prime")
            if S.intake == "held":
                S.intake = "low"   # the holder hands it to the bracket once a second pair of hands is free
                act("intake", "low")
            beat("re-primed, flow restored")
        # buy the floating intake as soon as affordable, deploy it (carry the crate, drop it in)
        if S.intake != "float" and float_deploy_at is None and S.money >= shop["float"]["price"]:
            S.money -= shop["float"]["price"]
            act("buy", "float")
            float_deploy_at = S.t + 45.0
            beat("bought FLOATING INTAKE")
        if float_deploy_at is not None and S.intake != "float" and S.t >= float_deploy_at:
            S.intake = "float"
            act("intake", "float")
            tier = 1
            beat("floating intake deployed: tracks the surface, primes itself")
        rack_cost = shop["rack2"]["price"] + shop["server"]["price"]
        if S.intake == "float" and len(S.racks) < 2 and S.money >= rack_cost:
            S.money -= rack_cost
            S.racks.append(dict(temp=T["rackAmbientC"], load=1.0, tripped=False))
            act("buy", "rack2")
            act("buy", "server")
            act("assemble", "rack2")
            beat("ordered and assembled the second rack (delivery time omitted)")
        if S.drop >= T["revealWalkDrop"] and boat_done_at is None:
            boat_done_at = S.t + T["salvageMinutes"] * 60
            beat("SPIT WALKABLE: crew walks out to the workboat")
        if boat_done_at is not None and not S.heavy and S.t >= boat_done_at:
            S.heavy = True
            act("heavy")
            beat("crane sets the HEAVY PUMP on the pontoon pad, coupled")

        if not caught and S.drop >= T["pontoonFreeDrop"]:
            caught = True
            beat("the float catches on its piling collars")
        if not first_visible and S.drop >= 0.15:
            first_visible = True
            beat("first fall clearly visible (15 cm on the piling marks)")
        if step_i % 10 == 0:
            states.append(dict(i=step_i, t=round(S.t, 3), drop=S.drop, money=S.money, primed=S.primed, cooling=S.cooling,
                               temp=max(r["temp"] for r in S.racks), work=S.progress, dogs=S.dogs))
        ev = S.step(dt)
        step_i += 1
        if ev:
            kind, c = ev
            if kind == "paid":
                beat(f"PAID ${c['pay']} for {c['title']}")
                if c["id"] == "final":
                    final_done = S.t
                    beat("FINALE: view back up at the original waterline")
            else:
                beat(f"FAILED {c['title']} (rush timer)")
            if not final_done:   # after THE BIG ONE the crew stops (the game refuses jobs during the finale, 2026-12-02)
                next_contract_at = S.t + 8.0
        if table and S.t - last_row >= 30.0:
            last_row = S.t
            rows.append((S.t, S.drop, S.money, S.intake, S.primed, S.cooling, S.used, S.compute,
                         max(r["temp"] for r in S.racks)))
    if trace:
        json.dump(dict(dt=dt, acts=acts, states=states), open(trace, "w"), indent=0)
    return T, S, beats, rows


def mmss(t):
    return f"{int(t // 60):2d}:{int(t % 60):02d}"


def describe_startup(tuning):
    shop = {entry["id"]: entry["price"] for entry in tuning["shop"]}
    budget = tuning["startMoney"] - shop["table"] - shop["laptop"]
    startup = tuning["startup"]
    automation = shop["pc"] + shop["rack2"] + shop["server"]
    orders = max(1, (automation - budget + startup["manualPay"] - 1) // startup["manualPay"])
    print(f"Starter balance after ordering table and laptop: ${budget}")
    print(f"Manual requests to fund PC, cabinet and first server: {orders} at ${startup['manualPay']} each")
    print(f"Each request has {startup['promptSeconds']} s to type and a {startup['renderSeconds']} s base render")
    print(f"Each deck extension costs {startup['planksPerDeck']} planks and {startup['tapePerDeck']} tape")
    ski = tuning["jetSki"]
    print(f"Jet ski: ${shop['jetski']}, {ski['deliverySeconds']:g} s surfacing, {ski['topSpeed'] * 3.6:.0f} km/h top speed")
    raid = tuning["raid"]
    print(f"Raids: first roll {raid['grace']:g} s after the first server, {raid['chance']:.0%} per check")
    print(f"Repairs: ${raid['pcCost']} PC, ${raid['rackCost']} rack, {raid['repairPlanks']} planks and {raid['repairTape']} tape per hull patch")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--crew", default="solo", choices=["solo", "duo"])
    ap.add_argument("--table", action="store_true")
    ap.add_argument("--json")
    ap.add_argument("--trace", help="actions + per-second states for the game's sim parity test")
    ap.add_argument("--startup", action="store_true", help="print the laptop-to-automation budget")
    a = ap.parse_args()
    T, S, beats, rows = run(a.crew, a.table, a.trace)
    if a.startup:
        describe_startup(T)
    print(f"crew={a.crew}  start money ${T['startMoney']}  litres/cooling-unit {T['litresPerCooling']:,}")
    for t, d, m, msg in beats:
        print(f"  {mmss(t)}  drop {d:5.2f} m  ${m:5d}  {msg}")
    print(f"end {mmss(S.t)}: drop {S.drop:.2f} m, litres {S.litres:,.0f}, dogs {S.dogs:,}, earned ${S.earned}, "
          f"failed rushes {S.failed}")
    if a.table:
        print("\n   time   drop  money  intake  primed cooling  used  compute  maxTemp")
        for t, d, m, it, p, c, u, cp, tt in rows:
            print(f"  {mmss(t)}  {d:5.2f}  {m:5d}  {it:7s} {str(p):6s} {c:5.2f}  {u:5.2f}  {cp:5.2f}   {tt:5.1f}")
    if a.json:
        json.dump(dict(beats=beats, end=dict(t=S.t, drop=S.drop, litres=S.litres, dogs=S.dogs, earned=S.earned)),
                  open(a.json, "w"), indent=1)
