using System;
using System.Net.Http;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

namespace KmdVoiceMvp
{
    public class AutoCadVoicePlugin
    {
        private const string CommandUrl = "http://127.0.0.1:18080/command";
        private static readonly HttpClient Http = new HttpClient();

        [CommandMethod("KMD_VOICE_MVP")]
        public void BuildFromVoiceJson()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            Database db = doc.Database;
            Editor ed = doc.Editor;

            string json = Http.GetStringAsync(CommandUrl).GetAwaiter().GetResult();
            using JsonDocument docJson = JsonDocument.Parse(json);
            JsonElement root = docJson.RootElement;

            string layerName = root.GetProperty("layer").GetString() ?? "KMD_PLATES";
            JsonElement geo = root.GetProperty("geometry");
            double length = geo.GetProperty("length_mm").GetDouble();
            double width = geo.TryGetProperty("width_mm", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetDouble() : 300.0;
            double thickness = geo.TryGetProperty("thickness_mm", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDouble() : 12.0;

            JsonElement origin = root.GetProperty("origin");
            double ox = origin.GetProperty("x").GetDouble();
            double oy = origin.GetProperty("y").GetDouble();
            double oz = origin.GetProperty("z").GetDouble();

            using (DocumentLock lk = doc.LockDocument())
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                LayerTable lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                ObjectId layerId = lt.Has(layerName) ? lt[layerName] : db.LayerZero;

                BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                Solid3d plate = new Solid3d();
                plate.CreateBox(length, width, thickness);
                plate.TransformBy(Matrix3d.Displacement(new Vector3d(ox, oy, oz + thickness / 2.0)));
                plate.LayerId = layerId;

                string regAppName = root.GetProperty("xdata").GetProperty("reg_app").GetString() ?? "KMD_VOICE_MVP";
                RegAppTable rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
                if (!rat.Has(regAppName))
                {
                    rat.UpgradeOpen();
                    var rec = new RegAppTableRecord { Name = regAppName };
                    rat.Add(rec);
                    tr.AddNewlyCreatedDBObject(rec, true);
                }

                string mark = root.GetProperty("xdata").GetProperty("mark").GetString() ?? "ФЛ-1";
                plate.XData = new ResultBuffer(
                    new TypedValue((int)DxfCode.ExtendedDataRegAppName, regAppName),
                    new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"MARK={mark}")
                );

                ms.AppendEntity(plate);
                tr.AddNewlyCreatedDBObject(plate, true);
                tr.Commit();
            }

            ed.WriteMessage($"\n[KMD_VOICE_MVP] Created plate in layer {layerName} from {CommandUrl}");
        }
    }
}
