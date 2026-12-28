using System.Text;
using RLRentalApp.Core.Interfaces;
using UglyToad.PdfPig;

namespace RLRentalApp.Web.Services;
public sealed class PdfTextReader : IPdfTextReader
{
    public string Read(byte[] content,string? password)
    {
        try
        {
            using var stream=new MemoryStream(content,false);
            using var document=string.IsNullOrWhiteSpace(password)?PdfDocument.Open(stream):PdfDocument.Open(stream,new ParsingOptions{Password=password});
            if(document.NumberOfPages>100) throw new InvalidOperationException("Upload at most 100 pages at a time.");
            var result=new StringBuilder();
            foreach(var page in document.GetPages())
            {
                // Group PdfPig words by approximate baseline, then sort left to right.
                // The legacy PdfPig package does not include DocumentLayoutAnalysis.
                var words=page.GetWords().OrderByDescending(w=>w.BoundingBox.Bottom).ToList();
                var lines=new List<List<UglyToad.PdfPig.Content.Word>>();
                foreach(var word in words)
                {
                    var line=lines.LastOrDefault();
                    if(line is null||Math.Abs(line[0].BoundingBox.Bottom-word.BoundingBox.Bottom)>3)
                    { line=[]; lines.Add(line); }
                    line.Add(word);
                }
                foreach(var line in lines) result.AppendLine(string.Join(" ",line.OrderBy(w=>w.BoundingBox.Left).Select(w=>w.Text)));
                if(words.Count==0) result.AppendLine(page.Text);
                if(result.Length>150000) throw new InvalidOperationException("Document contains too much text. Upload a smaller statement.");
            }
            return result.ToString();
        }
        catch(InvalidOperationException e) when(e.Message.StartsWith("Upload at most")||e.Message.StartsWith("Document contains")) {throw;}
        catch(Exception){throw new InvalidOperationException("Could not read the PDF. Check the file and password; encrypted or scanned PDFs may need special handling.");}
    }
}
