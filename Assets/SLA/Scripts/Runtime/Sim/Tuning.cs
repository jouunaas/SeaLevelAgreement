using System.Collections.Generic;
using UnityEngine;

namespace SLA.Sim
{
    /// <summary>Resources/SLA/tuning.json, the numbers Tools/pacing.py also reads. Field names match the file.</summary>
    public sealed class Tuning
    {
        public sealed class Contract { public string id, title, flavour; public int dogs, pay, tier; public float work, rush; public bool oc; }
        public sealed class ShopItem { public string id, title, flavour; public int price; }

        public int startMoney; public float startSeaLevel;
        public Vector4 oceanSwell, oceanCrossSwell;
        public float mistStart, mistRange, mistOpacity;
        public float diveEyeDepth;
        public float sharkInterval, gpuTierStep;
        public float[][] basin;
        public float litresPerCooling, pumpStarterRated, pumpHeavyRated, primeHoldSeconds, airLossSeconds, flowCurveExponent;
        public float submersionFull, submersionAir, submersionLoss, pontoonFreeDrop, bracketInletDepth, lowBracketInletY, floatInletDepth;
        public float hoseStartPayout, hoseMaxPayout, hosePayoutSpeed, hoseYankSlack;
        public float rackCompute, rackHeat, rackOcCompute, rackOcHeat, rackAmbientC, rackLoadC, rackDeficitC, rackTauSeconds;
        public float rackThrottleC, rackThrottleFloor, rackThrottleFullC, rackTripC, rackResumeC;
        public float revealWalkDrop, boatDeckY;
        public bool finalUnlockNeedsHeavyPump;
        public float publicRequestSeconds, publicRackLoad, extraServerCapacity;
        public int launchSubscribers, requestsPerSubscriber, maxSubscribers, payPerRequest, uplinkMbps;
        public Contract[] contracts;
        public ShopItem[] shop;
        public float deliveryWaitSeconds;
        public float jetSkiDeliverySeconds, jetSkiTopSpeed, jetSkiReverseSpeed, jetSkiAcceleration, jetSkiTurnRate, jetSkiGrip, jetSkiDriftGrip;
        public float raidGrace, raidCheckMin, raidCheckMax, raidChance, raidSpawnRange, raidAttackRange, raidBoatSpeed, raidAttackSeconds, raidShotSeconds;
        public float raidRepairPeriod, raidRepairWindow;
        public int raiderHealth, raidPlayerDamage, raidGearDamage, raidHullDamage, raidFlareDamage, raidRifleDamage, raidFlarePack, raidBandagePack,
            raidLootRounds, raidHeal, raidPcCost, raidRackCost, raidRepairPlanks, raidRepairTape, raidHullPatch;
        public float promptSeconds, renderSeconds, nextPromptSeconds, firstDriftSeconds, driftMinSeconds, driftMaxSeconds, driftSpeed;
        public int manualPay, planksPerPickup, planksPerDeck, tapePerDeck;

        static Tuning _i;
        // Wave vector (radians/metre), angular frequency and vertical amplitude, shared by CPU and GPU.
        static Vector4 Wave(float length, float height, float heading)
        {
            float k = 2 * Mathf.PI / Mathf.Max(1f, length);
            float angle = heading * Mathf.Deg2Rad;
            return new Vector4(k * Mathf.Sin(angle), k * Mathf.Cos(angle), Mathf.Sqrt(9.81f * k), height);
        }
        public static Tuning I => _i ??= Load(Resources.Load<TextAsset>("SLA/tuning").text);

        public static Tuning Load(string text)
        {
            var j = Json.Parse(text);
            var t = new Tuning
            {
                startMoney = j.I("startMoney"), startSeaLevel = j.F("startSeaLevel"),
                litresPerCooling = j.F("litresPerCooling"), pumpStarterRated = j.F("pumpStarterRated"), pumpHeavyRated = j.F("pumpHeavyRated"),
                primeHoldSeconds = j.F("primeHoldSeconds"), airLossSeconds = j.F("airLossSeconds"), flowCurveExponent = j.F("flowCurveExponent"),
                submersionFull = j.F("submersionFull"), submersionAir = j.F("submersionAir"), submersionLoss = j.F("submersionLoss"),
                pontoonFreeDrop = j.F("pontoonFreeDrop"), bracketInletDepth = j.F("bracketInletDepth"), lowBracketInletY = j.F("lowBracketInletY"),
                floatInletDepth = j.F("floatInletDepth"), hoseStartPayout = j.F("hoseStartPayout"), hoseMaxPayout = j.F("hoseMaxPayout"),
                hosePayoutSpeed = j.F("hosePayoutSpeed"), hoseYankSlack = j.F("hoseYankSlack"),
                rackCompute = j.F("rackCompute"), rackHeat = j.F("rackHeat"), rackOcCompute = j.F("rackOcCompute"), rackOcHeat = j.F("rackOcHeat"),
                rackAmbientC = j.F("rackAmbientC"), rackLoadC = j.F("rackLoadC"), rackDeficitC = j.F("rackDeficitC"), rackTauSeconds = j.F("rackTauSeconds"),
                rackThrottleC = j.F("rackThrottleC"), rackThrottleFloor = j.F("rackThrottleFloor"), rackThrottleFullC = j.F("rackThrottleFullC"),
                rackTripC = j.F("rackTripC"), rackResumeC = j.F("rackResumeC"),
                revealWalkDrop = j.F("revealWalkDrop"), boatDeckY = j.F("boatDeckY"), finalUnlockNeedsHeavyPump = j.B("finalUnlockNeedsHeavyPump"),
            };
            var b = j.Arr("basin");
            var ocean = j.Obj("oceanLook");
            t.oceanSwell = Wave(ocean.F("swellLength", 34), ocean.F("swellHeight", .22f), ocean.F("swellHeading", 58));
            t.oceanCrossSwell = Wave(ocean.F("crossLength", 19), ocean.F("crossHeight", .085f), ocean.F("crossHeading", -38));
            t.mistStart = ocean.F("mistStart", 75);
            t.mistRange = ocean.F("mistRange", 260);
            t.mistOpacity = ocean.F("mistOpacity", .09f);
            t.diveEyeDepth = ocean.F("diveEyeDepth", .85f);
            t.sharkInterval = Mathf.Max(55, ocean.F("sharkInterval", 165));
            var service = j.Obj("publicService");
            t.deliveryWaitSeconds = Mathf.Max(0, j.F("deliveryWaitSeconds", 20));
            var ski = j.Obj("jetSki");
            t.jetSkiDeliverySeconds = Mathf.Max(.1f, ski.F("deliverySeconds", 4.2f));
            t.jetSkiTopSpeed = ski.F("topSpeed", 14f);
            t.jetSkiReverseSpeed = ski.F("reverseSpeed", 3.4f);
            t.jetSkiAcceleration = ski.F("acceleration", 5.2f);
            t.jetSkiTurnRate = ski.F("turnRate", 76f);
            t.jetSkiGrip = ski.F("grip", 3.2f);
            t.jetSkiDriftGrip = ski.F("driftGrip", 1.15f);
            var raid = j.Obj("raid");
            t.raidGrace = raid.F("grace", 95); t.raidCheckMin = raid.F("checkMin", 55); t.raidCheckMax = raid.F("checkMax", 85);
            t.raidChance = raid.F("chance", .16f); t.raidSpawnRange = raid.F("spawnRange", 78); t.raidAttackRange = raid.F("attackRange", 15);
            t.raidBoatSpeed = raid.F("boatSpeed", 6); t.raidAttackSeconds = raid.F("attackSeconds", 31); t.raidShotSeconds = raid.F("shotSeconds", 2.45f);
            t.raiderHealth = raid.I("raiderHealth", 65); t.raidPlayerDamage = raid.I("playerDamage", 22); t.raidGearDamage = raid.I("gearDamage", 28);
            t.raidHullDamage = raid.I("hullDamage", 11); t.raidFlareDamage = raid.I("flareDamage", 40); t.raidRifleDamage = raid.I("rifleDamage", 36);
            t.raidFlarePack = raid.I("flarePack", 4); t.raidBandagePack = raid.I("bandagePack", 2); t.raidLootRounds = raid.I("lootRounds", 14);
            t.raidHeal = raid.I("heal", 45); t.raidPcCost = raid.I("pcCost", 40); t.raidRackCost = raid.I("rackCost", 65);
            t.raidRepairPlanks = raid.I("repairPlanks", 2); t.raidRepairTape = raid.I("repairTape", 1); t.raidHullPatch = raid.I("hullPatch", 45);
            t.raidRepairPeriod = Mathf.Max(.2f, raid.F("repairPeriod", 1.65f)); t.raidRepairWindow = raid.F("repairWindow", .11f);
            var start = j.Obj("startup");
            t.promptSeconds = start.F("promptSeconds", 75);
            t.renderSeconds = start.F("renderSeconds", 9);
            t.nextPromptSeconds = start.F("nextPromptSeconds", 7);
            t.manualPay = start.I("manualPay", 65);
            t.firstDriftSeconds = start.F("firstDriftSeconds", 28);
            t.driftMinSeconds = start.F("driftMinSeconds", 19);
            t.driftMaxSeconds = start.F("driftMaxSeconds", 34);
            t.driftSpeed = start.F("driftSpeed", .62f);
            t.planksPerPickup = start.I("planksPerPickup", 2);
            t.planksPerDeck = start.I("planksPerDeck", 4);
            t.tapePerDeck = start.I("tapePerDeck", 2);
            t.gpuTierStep = start.F("gpuTierStep", .18f);
            t.publicRequestSeconds = service.F("requestSeconds");
            t.publicRackLoad = service.F("idleRackLoad");
            t.extraServerCapacity = service.F("extraServerCapacity");
            t.launchSubscribers = service.I("launchSubscribers"); t.requestsPerSubscriber = service.I("requestsPerSubscriber");
            t.maxSubscribers = service.I("maxSubscribers"); t.payPerRequest = service.I("payPerRequest"); t.uplinkMbps = service.I("uplinkMbps");
            t.basin = new float[b.Count][];
            for (int i = 0; i < b.Count; i++) t.basin[i] = b[i].Floats();
            var cs = new List<Contract>();
            foreach (var c in j.Arr("contracts"))
                cs.Add(new Contract { id = c.S("id"), title = c.S("title"), flavour = c.S("flavour"), dogs = c.I("dogs"), pay = c.I("pay"), tier = c.I("tier"), work = c.F("work"), rush = c.F("rush"), oc = c.B("oc") });
            t.contracts = cs.ToArray();
            var ss = new List<ShopItem>();
            foreach (var s in j.Arr("shop")) ss.Add(new ShopItem { id = s.S("id"), title = s.S("title"), flavour = s.S("flavour"), price = s.I("price") });
            t.shop = ss.ToArray();
            return t;
        }

        public int ContractIndex(string id) { for (int i = 0; i < contracts.Length; i++) if (contracts[i].id == id) return i; return -1; }
        public int ShopIndex(string id) { for (int i = 0; i < shop.Length; i++) if (shop[i].id == id) return i; return -1; }
    }

    /// <summary>Litres removed ↔ metres dropped, from the per-metre area table (pacing.py Basin, integrated at 1 cm).</summary>
    public sealed class Basin
    {
        readonly float[][] _table;
        readonly List<double> _cum = new();   // litres to drop k cm
        public Basin(float[][] table)
        {
            _table = table;
            _cum.Add(0);
        }

        public double Area(double d)
        {
            var t = _table;
            if (d <= t[0][0]) return t[0][1];
            for (int i = 0; i < t.Length - 1; i++)
                if (d <= t[i + 1][0])
                {
                    double k = (d - t[i][0]) / (t[i + 1][0] - t[i][0]);
                    return t[i][1] + (t[i + 1][1] - t[i][1]) * k;
                }
            return t[t.Length - 1][1];
        }

        /// <summary>Metres dropped for the litres removed: whole centimetres by the table, then linear inside the next one.</summary>
        public double LitresToDrop(double litres)
        {
            int k = 0;
            while (true)
            {
                while (_cum.Count <= k + 1)
                {
                    int n = _cum.Count - 1;
                    double mid = (n + 0.5) * 0.01;
                    _cum.Add(_cum[n] + Area(mid) * 0.01 * 1000.0);
                }
                if (_cum[k + 1] > litres) break;
                k++;
            }
            double span = _cum[k + 1] - _cum[k];
            return k * 0.01 + 0.01 * (litres - _cum[k]) / span;
        }
    }
}
