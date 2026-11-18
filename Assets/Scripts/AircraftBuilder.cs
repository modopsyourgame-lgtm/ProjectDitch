using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 생성 시 쓴 AircraftSpec 을 GameObject 에 보관한다.
    /// DitchingAircraft 는 spec 이 명시되지 않으면 이것을 찾아 쓴다.
    /// 그래서 Builder 와 컴포넌트가 '같은 spec 객체' 를 공유한다 — 값의 출처가 하나다.
    /// </summary>
    public class AircraftSpecHolder : MonoBehaviour
    {
        public AircraftSpec spec;
    }

    /// <summary>
    /// 박스 프리미티브만으로 기체를 만든다. 모델 에셋 없음.
    /// 로컬 축: +Z 전방, +Y 상방, +X 우측 (Unity 규약)
    ///
    /// 형상·질량은 전부 AircraftSpec 에서 읽는다. 이 파일에는 숫자가 없다.
    /// 관성텐서/무게중심은 콜라이더 조합에서 Unity 가 자동 계산하도록 둔다.
    /// </summary>
    public static class AircraftBuilder
    {
        /// <summary>spec 없이 부르면 A320 이다.</summary>
        public static GameObject Build(string goName) => Build(goName, A320Spec.Create());

        public static GameObject Build(string goName, AircraftSpec spec)
        {
            if (spec == null) spec = A320Spec.Create();
            var root = new GameObject(goName);
            root.AddComponent<AircraftSpecHolder>().spec = spec;

            AddBox(root.transform, "Fuselage", new Vector3(0f, 0f, 0f),
                   new Vector3(spec.fuselageWidth, spec.fuselageHeight, spec.fuselageLength));

            float wingCx = (spec.wingRootX + spec.wingTipX) * 0.5f;
            AddBox(root.transform, "WingRight", new Vector3(+wingCx, spec.wingY, spec.wingZ),
                   new Vector3(spec.wingPanelSpan, spec.wingThickness, spec.wingChord));
            AddBox(root.transform, "WingLeft", new Vector3(-wingCx, spec.wingY, spec.wingZ),
                   new Vector3(spec.wingPanelSpan, spec.wingThickness, spec.wingChord));

            AddBox(root.transform, "VerticalTail", new Vector3(0f, spec.vTailY, spec.vTailZ),
                   new Vector3(spec.vTailThickness, spec.vTailHeight, spec.vTailChord));

            AddBox(root.transform, "HorizontalTail", new Vector3(0f, spec.hTailY, spec.hTailZ),
                   new Vector3(spec.hTailSpan, spec.hTailThickness, spec.hTailChord));

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = spec.massKg;                 // 질량의 유일한 출처는 spec.massKg 다
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.maxAngularVelocity = 50f;          // 기본 7 rad/s 클램프는 스핀을 왜곡한다
            rb.automaticCenterOfMass = true;      // 박스 조합에서 자동
            rb.automaticInertiaTensor = true;     // 박스 조합에서 자동

            return root;
        }

        static void AddBox(Transform parent, string name, Vector3 localCenter, Vector3 localScale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCenter;
            go.transform.localScale = localScale;
            // 프리미티브 콜라이더는 관성텐서 자동 계산을 위해 남겨둔다.
            // 수면은 콜라이더가 없으므로 강체 충돌은 발생하지 않는다.
        }
    }
}
