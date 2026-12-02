using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.Tests.Pdf;

public sealed class PdfHistoryTests
{
    [Fact]
    public void UndoThenRedo_WalkThroughContents()
    {
        var history = new PdfHistory();
        byte[] a = [1], b = [2], c = [3];

        history.Record(a);
        history.Record(b);

        Assert.Same(b, history.UndoTarget);
        history.Undone(c);
        Assert.Same(a, history.UndoTarget);
        Assert.Same(c, history.RedoTarget);

        history.Redone(b);
        Assert.Same(b, history.UndoTarget);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void NewChange_ClearsRedo()
    {
        var history = new PdfHistory();
        history.Record([1]);
        history.Undone([2]);

        history.Record([3]);

        Assert.False(history.CanRedo);
    }

    [Fact]
    public void Capacity_ForgetsOldestSteps()
    {
        var history = new PdfHistory();
        for (var i = 0; i < PdfHistory.Capacity + 5; i++)
        {
            history.Record([(byte)i]);
        }

        var steps = 0;
        while (history.CanUndo)
        {
            history.Undone([0]);
            steps++;
        }

        Assert.Equal(PdfHistory.Capacity, steps);
    }

    [Fact]
    public void MaxBytes_ForgetsOldestStepsOfLargeDocument()
    {
        var history = new PdfHistory(maxBytes: 250);
        for (var i = 0; i < 5; i++)
        {
            history.Record(new byte[100]);
        }

        Assert.Equal(2, history.UndoCount);
        Assert.Equal(200, history.Bytes);
    }

    [Fact]
    public void MaxBytes_AlwaysKeepsLastStep()
    {
        var history = new PdfHistory(maxBytes: 10);
        var previous = new byte[100];

        history.Record(new byte[100]);
        history.Record(previous);

        Assert.Equal(1, history.UndoCount);
        Assert.Same(previous, history.UndoTarget);
    }

    [Fact]
    public void Bytes_FollowUndoRedoAndClear()
    {
        var history = new PdfHistory();
        history.Record(new byte[10]);
        history.Record(new byte[20]);
        Assert.Equal(30, history.Bytes);

        history.Undone(new byte[40]);
        Assert.Equal(50, history.Bytes);

        history.Redone(new byte[20]);
        Assert.Equal(30, history.Bytes);

        history.Undone(new byte[40]);
        history.Record(new byte[5]);
        Assert.Equal(15, history.Bytes);

        history.Clear();
        Assert.Equal(0, history.Bytes);
    }

    [Fact]
    public void Undo_WhenEmpty_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new PdfHistory().Undone([1]));
    }
}
