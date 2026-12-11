// 小木架（12-11 PICO 反馈：有时够不到道具，被桌子挡住）：弹盒、补给盘不再平放在桌面上，而是放在一个 10 cm 高的小木架上、
// 挪到桌子靠玩家的那一边。手不用贴着桌面去捏（贴着桌面手部追踪容易丢、真实桌面高度有一两厘米误差时道具还会“沉”进桌里）。
// 用积木库里现成的木梁 / 木柱网格拼：一块台板 + 四条腿，和积木同一种手绘着色器。
using UnityEngine;

namespace PaperSiege
{
    public static class Riser
    {
        public const float Height = 0.10f;

        /// <summary>在 pos（桌面上的点）立一个台面 w × d（米）、高 Height 的小木架，返回架子根节点（台面顶 = pos + 上 Height）</summary>
        public static Transform Build(Transform parent, string name, Vector3 pos, Quaternion rot, float w, float d)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(pos, rot);
            var lib = BlockLibrary.I;
            var mat = lib ? lib.Paint(Paint.Bare) : null;
            const float boardT = 0.016f, legW = 0.018f;
            Piece(root, lib, "W_Beam", mat, new Vector3(0, Height - boardT, 0), new Vector3(w, boardT, d), Quaternion.identity);
            float lx = w * 0.5f - legW, lz = d * 0.5f - legW;
            foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                Piece(root, lib, "W_Pillar", mat, new Vector3(sx * lx, 0, sz * lz), new Vector3(legW, Height - boardT, legW), Quaternion.identity);
            return root;
        }

        /// <summary>按积木定义尺寸把网格缩放到 size（米），网格原点在底面中心</summary>
        static void Piece(Transform root, BlockLibrary lib, string id, Material mat, Vector3 localPos, Vector3 size, Quaternion r)
        {
            var g = new GameObject(id);
            g.transform.SetParent(root, false);
            g.transform.localPosition = localPos; g.transform.localRotation = r;
            var def = BlockLibrary.Def(id);
            var meshes = lib ? lib.Meshes(id) : null;
            if (def != null && meshes != null && meshes.lod1 && mat)
            {
                g.AddComponent<MeshFilter>().sharedMesh = meshes.lod1;
                var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                var s = def.size * BlockLibrary.G;
                g.transform.localScale = new Vector3(size.x / s.x, size.y / s.y, size.z / s.z);
            }
            else
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(g.transform, false);
                c.transform.localPosition = new Vector3(0, 0.5f, 0);
                g.transform.localScale = size;
            }
        }
    }
}
