// Get header
var rcvHead = ds.RcvHead.FirstOrDefault();
if (rcvHead == null) return;
if (!Convert.ToBoolean(rcvHead["EntryOK_c"])) return;

string company  = Session.CompanyID;
int vendorNum  = (int)rcvHead.VendorNum;
string purPoint  = rcvHead.PurPoint;
string packSlip  = rcvHead.PackSlip;
int successCount = 0;
int skippedCount = 0;
var errorLines   = new System.Collections.Generic.List<string>();

// Get RcvDtl
var lines = (from d in Db.RcvDtl
             where d.Company   == company
                && d.VendorNum == vendorNum
                && d.PurPoint  == purPoint
                && d.PackSlip  == packSlip
             select d).ToList();

foreach (var r in lines)

{
    string partNum = r.PartNum;
    string lotNum  = r.LotNum;

    if (string.IsNullOrWhiteSpace(lotNum))
    {
        skippedCount++;
        continue;
    }
    try
    {
        string  sampleNum   = r["csgSampleNum_c"]?.ToString() ?? "";
        int sugarAdj = 0;
        var rawSugar = r["bmfSugarAdj_c"];
        if (rawSugar != null && rawSugar != DBNull.Value)
        {
          sugarAdj = Convert.ToInt32(rawSugar);
        }
        var partLot = (from pl in Db.PartLot
                       where pl.Company == company
                          && pl.PartNum == partNum
                          && pl.LotNum  == lotNum
                       select pl).FirstOrDefault();
        if (partLot == null)
        {
            errorLines.Add($"Line {r.PackLine}: PartLot not found (Part: {partNum}, Lot: {lotNum})");
            continue;
        }
        partLot["csgSampleNum_c"] = sampleNum;
        partLot["bmfSugarAdj_c"]  = sugarAdj;
     
        successCount++;
    }
    catch (Exception ex)
    {
        errorLines.Add($"Line {r.PackLine}: {ex.Message}");
    }
}

//Save 
Db.Validate();

//Reset flag
CallService<Erp.Contracts.ReceiptSvcContract>(ReceiptSvc =>
{
    var rcvTS = ReceiptSvc.GetByID(vendorNum, purPoint, packSlip);
    var head  = rcvTS.RcvHead.FirstOrDefault();
    if (head != null)
    {
        head["EntryOK_c"] = false;
        head.RowMod = "U";
        ReceiptSvc.Update(ref rcvTS);
    }
});
// debug results
if (errorLines.Count == 0)
{
    this.PublishInfoMessage(
        $"Lot attributes updated. {successCount} updated" +
        (skippedCount > 0 ? $", {skippedCount} skipped (no lot)." : "."),
        Ice.Common.BusinessObjectMessageType.Information,
        Ice.Bpm.InfoMessageDisplayMode.Individual,
        "", ""
    );
}

else
{
    string detail = string.Join("\n", errorLines.Take(10));
    if (errorLines.Count > 10) detail += "\n...truncated...";
    this.PublishInfoMessage(
        $"Completed with issues. {successCount} succeeded, {errorLines.Count} failed:\n{detail}",
        Ice.Common.BusinessObjectMessageType.Warning,
        Ice.Bpm.InfoMessageDisplayMode.Individual,
        "", ""
    );
}