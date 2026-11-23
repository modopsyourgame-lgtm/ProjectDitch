using System.Collections.Generic;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>기체 계측을 읽고 경고를 기록한다. 기어·플랩은 경고에 전달하는 조작 상태다.</summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(DitchingAircraft), typeof(AudioSource))]
    public sealed class ScenarioFlightAlerts : MonoBehaviour
    {
        const float MetersPerFoot = 0.3048f;
        const float KnotsPerMps = 3600f / 1852f;
        const float RepeatClearanceFraction = 0.8f; // Honeywell Mode 1 / 4: 20% degradation.

        public TerrainField terrain;
        public bool GearDown { get; set; }
        public bool LandingFlaps { get; set; }
        public float RadioAltitudeFeet { get; private set; }
        public FlightAlertState State { get; private set; }
        public int LastCalloutFeet { get; private set; }
        internal FlightAlert PlayingAlert => speaker != null && speaker.isPlaying ? playing : FlightAlert.None;
        internal int PlayingCalloutFeet { get; private set; }

        readonly FlightAlertLogic logic = new FlightAlertLogic();
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly FlightAlertEquipment DefaultEquipment = new FlightAlertEquipment();
        static readonly FlightAlertConditions DefaultConditions = new FlightAlertConditions();
        DitchingAircraft aircraft;
        AudioSource speaker;
        FlightAlert playing;
        bool announcedSelection;
        float lastAnnouncementFeet;

        void Awake()
        {
            aircraft = GetComponent<DitchingAircraft>();
            speaker = GetComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0f;
        }

        public void ResetFlight()
        {
            logic.Reset();
            GearDown = false;
            LandingFlaps = false;
            State = default;
            RadioAltitudeFeet = 0f;
            LastCalloutFeet = 0;
            announcedSelection = false;
            StopPlayback();
        }

        void OnDisable() => StopPlayback();

        void FixedUpdate()
        {
            if (aircraft.Rb == null || terrain == null) return;

            RadioAltitudeFeet = terrain.RadioAltitudeM(aircraft.Rb.worldCenterOfMass) / MetersPerFoot;
            // 프로젝트 대기 모델의 밀도비를 이용한 저속 CAS 근사(EAS).
            float densityRatio = Atmosphere.Density(aircraft.Altitude) / Atmosphere.RhoSeaLevel;
            float knots = aircraft.Airspeed * Mathf.Sqrt(densityRatio) * KnotsPerMps;
            float wingAlpha = 0f;
            foreach (var panel in aircraft.Surfaces)
            {
                if (panel.section == Section.LeftWing || panel.section == Section.RightWing)
                    wingAlpha = Mathf.Max(wingAlpha, Mathf.Abs(panel.lastAlphaDeg));
            }

            var sample = new FlightAlertSample(RadioAltitudeFeet, aircraft.SinkRate * 60f / MetersPerFoot,
                knots, aircraft.RollDeg(), wingAlpha, GearDown, LandingFlaps,
                aircraft.Spec.hasStickShaker, !aircraft.HasTouched);
            Refresh(sample);
        }

        void Refresh(FlightAlertSample sample)
        {
            var equipment = aircraft.Spec.alertEquipment ?? DefaultEquipment;
            var conditions = terrain?.Definition?.alertConditions ?? DefaultConditions;
            var available = conditions.AvailableFor(equipment);
            var next = logic.Update(sample, available, conditions.CalloutsFor(equipment));
            if (next.Active != State.Active || next.CalloutFeet != 0)
            {
                Debug.Log($"[Flight alert] t={aircraft.SimTime:F2}s RA={sample.RadioFeet:F1}ft " +
                    $"sink={sample.DescentFpm:F0}fpm CAS~={sample.ComputedKnots:F1}kt bank={sample.BankDegrees:F1}° " +
                    $"wing AoA={sample.WingAlphaDegrees:F1}° gearDown={GearDown} landingFlaps={LandingFlaps} " +
                    $"active={next.Active} selected={next.Selected} callout={next.CalloutFeet}ft shaker={next.StickShaker}", this);
            }
            if (next.Selected != State.Selected) announcedSelection = false;
            if (next.Selected == FlightAlert.AltitudeCallout) LastCalloutFeet = next.CalloutFeet;
            State = next;

            if (!sample.Airborne || (playing & ~available) != 0 ||
                (playing != FlightAlert.AltitudeCallout && (playing & next.Active) == 0) ||
                (int)next.Selected > (int)playing)
                StopPlayback();

            if (next.Selected == FlightAlert.None ||
                (speaker.isPlaying && (int)playing > (int)next.Selected)) return;

            bool repeat = DegradesWithClearance(next.Selected) &&
                sample.RadioFeet < lastAnnouncementFeet &&
                sample.RadioFeet <= RepeatClearanceFraction * lastAnnouncementFeet &&
                !speaker.isPlaying;
            if (announcedSelection && !repeat && next.Selected != FlightAlert.AltitudeCallout) return;

            announcedSelection = true;
            lastAnnouncementFeet = sample.RadioFeet;
            Speak(next);
        }

        static bool DegradesWithClearance(FlightAlert alert)
            => alert == FlightAlert.SinkRate || alert == FlightAlert.TooLowTerrain ||
               alert == FlightAlert.TooLowGear || alert == FlightAlert.TooLowFlaps;

        void StopPlayback()
        {
            if (playing == FlightAlert.None) return;
            speaker.Stop();
            playing = FlightAlert.None;
            PlayingCalloutFeet = 0;
        }

        void Speak(FlightAlertState state)
        {
            AudioClip clip = GetClip(state.Selected, state.CalloutFeet, state.StickShaker);
            if (clip == null) return;

            speaker.clip = clip;
            speaker.loop = state.Selected == FlightAlert.PullUp || state.Selected == FlightAlert.Stall;
            playing = state.Selected;
            PlayingCalloutFeet = state.Selected == FlightAlert.AltitudeCallout ? state.CalloutFeet : 0;
            speaker.Play();
        }

        internal bool HasClip(FlightAlert alert, int calloutFeet, bool stickShaker)
            => GetClip(alert, calloutFeet, stickShaker) != null;

        AudioClip GetClip(FlightAlert alert, int calloutFeet, bool stickShaker)
        {
            string key = alert switch
            {
                FlightAlert.Stall => stickShaker ? "stick_shaker" : "stall",
                FlightAlert.PullUp => "pull_up",
                FlightAlert.TooLowTerrain => "too_low_terrain",
                FlightAlert.AltitudeCallout => $"ra_{calloutFeet}",
                FlightAlert.TooLowGear => "too_low_gear",
                FlightAlert.TooLowFlaps => "too_low_flaps",
                FlightAlert.SinkRate => "sink_rate",
                FlightAlert.BankAngle => "bank_angle",
                _ => null
            };
            if (key == null) return null;
            if (!clips.TryGetValue(key, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>("FlightAlerts/" + key);
                clips.Add(key, clip);
            }
            return clip;
        }
    }
}
