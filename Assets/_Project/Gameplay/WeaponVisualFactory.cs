using UnityEngine;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 武器可视化工厂（灰盒）：按 WeaponId 用图元拼装可辨识的武器轮廓——与怪物占位胶囊同一口径，
    // 正式武器美术到位后给 WeaponDefinition.VisualPrefab 接 prefab，本工厂自动让位（WeaponMount 优先直载）。
    // 尺寸按 Mixamo 骨骼局部单位标定（手骨 lossyScale≈0.93，WeaponMount 已做反除补偿）：
    // 0.84 单位长的锤斧柄 ≈ 世界 0.78m，对 1.8m 身高成比例。
    //
    // 【握把挂载点约定（WeaponMount 靠它把武器"穿"进手掌）】
    // 每把武器的根下都有一个名为 Grip 的直接子物体：
    //   - 原点   = 掌心握点（手应该握在柄的哪个高度）
    //   - 旋转   = 武器在锚基座内的"持法"：锚基座 +Y=世界上、+Z=玩家前方——
    //              (0,0,0)=柄竖直朝上（剑/弓/矛竖持）；(90,0,0)=柄倒向水平前方、刃朝下（斧横持）
    //   - 注意：Grip.rotation 不参与轴向归一（会被对齐抵消），它就是持法差异本身
    // 正式美术 prefab 沿用同一约定即可被直接识别（缺 Grip 回退根对齐=武器"立"在手旁的旧口径）。
    public static class WeaponVisualFactory
    {
        private static Material _steel;
        private static Material _grip;
        private static Material _wax;
        private static Material _rope;

        public static GameObject Build(WeaponDefinition weapon)
        {
            if (weapon == null) return null;
            switch (weapon.WeaponId)
            {
                case "W02": return BuildSword("IronSword", blade: 0.66f, guard: 0.20f);
                case "W04": return BuildSword("Dagger", blade: 0.30f, guard: 0.12f);
                case "W03": return BuildBow();
                case "W05": return BuildHammerAxe();
                case "W07": return BuildFlail();
                case "W08": return BuildCrowbar();
                case "W09": return BuildSpear();
                default: return BuildRod(); // 未特化的武器：一根通用杆，先握上再说
            }
        }

        // —— 剑系（W02 铁剑 / W04 多用匕首）：柄-护手-剑身-配重球；握点在柄中段 ——
        private static GameObject BuildSword(string name, float blade, float guard)
        {
            var root = NewRoot(name);
            Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.03f, 0.09f, 0.03f), new Vector3(0f, 0.05f, 0f));        // 柄
            Part(root, PrimitiveType.Cube, Steel, new Vector3(guard, 0.025f, 0.05f), new Vector3(0f, 0.155f, 0f));          // 护手
            Part(root, PrimitiveType.Cube, Steel, new Vector3(0.05f, blade * 0.5f, 0.015f), new Vector3(0f, 0.16f + blade * 0.5f, 0f)); // 剑身
            Part(root, PrimitiveType.Sphere, Steel, Vector3.one * 0.035f, new Vector3(0f, -0.04f, 0f));                   // 配重
            AddGrip(root, new Vector3(0f, 0.05f, 0f), Vector3.zero); // 剑：柄竖直、刃朝前
            return root;
        }

        // —— W05 锤斧：木柄 + 横置锤头 + 斧刃楔块；横持：柄水平指向前方、手握柄尾段、锤头在前端 ——
        private static GameObject BuildHammerAxe()
        {
            var root = NewRoot("HammerAxe");
            Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.035f, 0.42f, 0.035f), new Vector3(0f, 0.46f, 0f));     // 柄（全长 0.84）
            Part(root, PrimitiveType.Cube, Steel, new Vector3(0.07f, 0.15f, 0.26f), new Vector3(0f, 0.86f, 0f));           // 锤头（+Z=打击面）
            Part(root, PrimitiveType.Cube, Steel, new Vector3(0.02f, 0.20f, 0.16f), new Vector3(0f, 0.84f, -0.185f));      // 斧刃（比锤头高，-Z 侧刃口；与锤头重叠成一体）
            AddGrip(root, new Vector3(0f, 0.18f, 0f), new Vector3(90f, 0f, 0f)); // 横持：柄轴倒向锚 +Z（玩家前方），握点在柄尾段（柄尾在拳后 0.14、锤头在前方 0.70）
            return root;
        }

        // —— W03 短弓：两段斜梁成弧 + 弦；握点=弓把 ——
        private static GameObject BuildBow()
        {
            var root = NewRoot("ShortBow");
            Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.028f, 0.14f, 0.028f), new Vector3(0f, 0.16f, 0f));     // 握把
            var upper = Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.026f, 0.26f, 0.026f), new Vector3(0f, 0.48f, -0.10f));
            upper.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);
            var lower = Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.026f, 0.26f, 0.026f), new Vector3(0f, -0.16f, -0.10f));
            lower.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            Part(root, PrimitiveType.Cube, Rope, new Vector3(0.012f, 0.52f, 0.012f), new Vector3(0f, 0.16f, -0.24f));     // 弦
            AddGrip(root, new Vector3(0f, 0.16f, 0f), Vector3.zero); // 弓：竖直持
            return root;
        }

        // —— W07 烛台连枷：柄 + 链 + 蜡球；握点在下段柄 ——
        private static GameObject BuildFlail()
        {
            var root = NewRoot("CenserFlail");
            Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.03f, 0.20f, 0.03f), new Vector3(0f, 0.22f, 0f));
            Part(root, PrimitiveType.Sphere, Steel, Vector3.one * 0.045f, new Vector3(0f, 0.46f, 0f));   // 链节1
            Part(root, PrimitiveType.Sphere, Steel, Vector3.one * 0.045f, new Vector3(0f, 0.56f, 0f));  // 链节2
            Part(root, PrimitiveType.Sphere, Wax, Vector3.one * 0.14f, new Vector3(0f, 0.70f, 0f));      // 蜡球
            AddGrip(root, new Vector3(0f, 0.12f, 0f), Vector3.zero); // 连枷：竖直持（球朝上）
            return root;
        }

        // —— W08 撬墓撬棍：长杆 + 顶端撬钩；握点在中上段 ——
        private static GameObject BuildCrowbar()
        {
            var root = NewRoot("Crowbar");
            Part(root, PrimitiveType.Cylinder, Steel, new Vector3(0.028f, 0.30f, 0.028f), new Vector3(0f, 0.34f, 0f));
            var hook = Part(root, PrimitiveType.Cylinder, Steel, new Vector3(0.028f, 0.09f, 0.028f), new Vector3(0f, 0.70f, 0.07f));
            hook.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
            AddGrip(root, new Vector3(0f, 0.40f, 0f), Vector3.zero); // 撬棍：竖直持
            return root;
        }

        // —— W09 猎人短矛：长杆 + 矛尖 + 红布结；握点=携行平衡位（中上段）——
        private static GameObject BuildSpear()
        {
            var root = NewRoot("HunterSpear");
            Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.026f, 0.52f, 0.026f), new Vector3(0f, 0.56f, 0f));
            Part(root, PrimitiveType.Cube, Steel, new Vector3(0.045f, 0.20f, 0.045f), new Vector3(0f, 1.18f, 0f));  // 矛尖
            Part(root, PrimitiveType.Cube, Wax, new Vector3(0.07f, 0.05f, 0.07f), new Vector3(0f, 1.04f, 0f));     // 红布结（蜡色代用）
            AddGrip(root, new Vector3(0f, 0.68f, 0f), Vector3.zero); // 矛：竖直携行
            return root;
        }

        // —— 兜底：通用短杆 ——
        private static GameObject BuildRod()
        {
            var root = NewRoot("Rod");
            Part(root, PrimitiveType.Cylinder, Grip, new Vector3(0.03f, 0.28f, 0.03f), new Vector3(0f, 0.30f, 0f));
            AddGrip(root, new Vector3(0f, 0.30f, 0f), Vector3.zero); // 兜底杆：竖直持
            return root;
        }

        // —— 构建辅助 ——

        private static GameObject NewRoot(string name)
        {
            var go = new GameObject("WeaponVisual_" + name);
            return go;
        }

        // 握把挂载点（约定见类注释）：+Y=柄轴朝武器头、+Z=打击/刃方向；
        // rotationEuler 在锚基座内旋转武器（锚基座：+Y=世界上、+Z=玩家前方）——
        // 例：斧 (90,0,0)=柄倒向水平前方、刃朝下（横持）；剑 (0,0,0)=柄竖直刃朝前。
        private static void AddGrip(GameObject root, Vector3 localPosition, Vector3 rotationEuler)
        {
            var grip = new GameObject("Grip");
            grip.transform.SetParent(root.transform, false);
            grip.transform.localPosition = localPosition;
            grip.transform.localRotation = Quaternion.Euler(rotationEuler);
        }

        private static GameObject Part(GameObject parent, PrimitiveType type, Material material, Vector3 scale, Vector3 localPosition)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = type.ToString();
            Object.Destroy(part.GetComponent<Collider>()); // 手持武器不参与碰撞（掉落物判定走拾取块触发区）
            part.transform.SetParent(parent.transform, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }

        private static Material Steel
        {
            get
            {
                if (_steel == null) _steel = MakeMat(new Color(0.72f, 0.74f, 0.78f), 0.55f, 0.5f);
                return _steel;
            }
        }

        private static Material Grip
        {
            get
            {
                if (_grip == null) _grip = MakeMat(new Color(0.30f, 0.20f, 0.11f), 0.05f, 0.10f);
                return _grip;
            }
        }

        private static Material Wax
        {
            get
            {
                if (_wax == null) _wax = MakeMat(new Color(0.78f, 0.62f, 0.24f), 0.05f, 0.20f);
                return _wax;
            }
        }

        private static Material Rope
        {
            get
            {
                if (_rope == null) _rope = MakeMat(new Color(0.55f, 0.50f, 0.42f), 0.05f, 0.15f);
                return _rope;
            }
        }

        private static Material MakeMat(Color color, float metallic, float smoothness)
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.color = color;
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Glossiness", smoothness);
            return mat;
        }
    }
}
