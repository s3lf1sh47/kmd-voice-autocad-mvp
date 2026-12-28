using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

namespace KmdVoiceMvp
{
    public sealed class HoleSpec
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Diameter { get; set; }
    }

    public sealed class KmdCommand
    {
        public string ElementType { get; set; } = "plate"; // plate | column | beam
        public string Profile { get; set; } = "PL-12";
        public double Length { get; set; } = 300.0;
        public double Width { get; set; } = 200.0;
        public double Thickness { get; set; } = 12.0;
        public double FlangeWidth { get; set; } = 200.0;
        public double FlangeThickness { get; set; } = 14.0;
        public double WebThickness { get; set; } = 9.0;
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public double OffsetZ { get; set; }
        public List<HoleSpec> Holes { get; set; } = new();
    }

    public class AutoCadVoicePlugin
    {
        private const string RegAppName = "KMD_VOICE_MVP";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        [CommandMethod("KMD_VOICE_MVP")]
        public void BuildFromVoiceJson()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var db = doc.Database;
            var ed = doc.Editor;

            KmdCommand cmd;
            try
            {
                var json = Http.GetStringAsync("http://127.0.0.1:18080/command").GetAwaiter().GetResult();
                cmd = JsonSerializer.Deserialize<KmdCommand>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                }) ?? new KmdCommand();
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n[KMD_VOICE_MVP] HTTP error: {ex.Message}");
                return;
            }

            using var tr = db.TransactionManager.StartTransaction();
            EnsureRegApp(db, tr, RegAppName);

            var ms = (BlockTableRecord)tr.GetObject(
                SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);

            Solid3d solid = BuildElementSolid(cmd);
            solid.TransformBy(Matrix3d.Displacement(new Vector3d(cmd.OffsetX, cmd.OffsetY, cmd.OffsetZ)));

            foreach (var hole in cmd.Holes)
            {
                using var cutter = new Solid3d();
                double depth = Math.Max(cmd.Thickness, cmd.Length) * 4.0 + 40.0;
                cutter.CreateFrustum(depth, hole.Diameter * 0.5, hole.Diameter * 0.5, hole.Diameter * 0.5);
                cutter.TransformBy(Matrix3d.Displacement(new Vector3d(hole.X, hole.Y, 0)));
                solid.BooleanOperation(BooleanOperationType.BoolSubtract, cutter);
            }

            ms.AppendEntity(solid);
            tr.AddNewlyCreatedDBObject(solid, true);
            AttachXData(solid, cmd);

            tr.Commit();
            ed.WriteMessage($"\n[KMD_VOICE_MVP] Created {cmd.ElementType} ({cmd.Profile}), holes: {cmd.Holes.Count}");
        }

        private static Solid3d BuildElementSolid(KmdCommand cmd)
        {
            var kind = (cmd.ElementType ?? "plate").ToLowerInvariant();
            if (kind == "column" || kind == "beam")
            {
                return BuildISectionSolid(cmd);
            }

            var plate = new Solid3d();
            plate.CreateBox(cmd.Length, cmd.Width, cmd.Thickness);
            return plate;
        }

        private static Solid3d BuildISectionSolid(KmdCommand cmd)
        {
            double h = Math.Max(cmd.Length, 120.0);
            double bf = Math.Max(cmd.FlangeWidth, 100.0);
            double tf = Math.Max(cmd.FlangeThickness, 8.0);
            double tw = Math.Max(cmd.WebThickness, 6.0);
            double run = Math.Max(cmd.Width, 500.0);

            // Контур двутавра в плоскости XY с последующим выдавливанием по Z
            var pts = new Point2dCollection
            {
                new(-bf / 2, -h / 2),
                new(bf / 2, -h / 2),
                new(bf / 2, -h / 2 + tf),
                new(tw / 2, -h / 2 + tf),
                new(tw / 2, h / 2 - tf),
                new(bf / 2, h / 2 - tf),
                new(bf / 2, h / 2),
                new(-bf / 2, h / 2),
                new(-bf / 2, h / 2 - tf),
                new(-tw / 2, h / 2 - tf),
                new(-tw / 2, -h / 2 + tf),
                new(-bf / 2, -h / 2 + tf)
            };

            using var pl = new Polyline(pts.Count);
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0, 0, 0);
            pl.Closed = true;

            using var curves = new DBObjectCollection { pl };
            using var regions = Region.CreateFromCurves(curves);
            var region = (Region)regions[0];

            var solid = new Solid3d();
            solid.Extrude(region, run, 0.0);
            return solid;
        }

        private static void EnsureRegApp(Database db, Transaction tr, string appName)
        {
            var regTable = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (!regTable.Has(appName))
            {
                regTable.UpgradeOpen();
                var rec = new RegAppTableRecord { Name = appName };
                regTable.Add(rec);
                tr.AddNewlyCreatedDBObject(rec, true);
            }
        }

        private static void AttachXData(Entity ent, KmdCommand cmd)
        {
            ent.XData = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, RegAppName),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"TYPE={cmd.ElementType}"),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"PROFILE={cmd.Profile}"),
                new TypedValue((int)DxfCode.ExtendedDataInteger32, cmd.Holes.Count)
            );
        }
    }
}
