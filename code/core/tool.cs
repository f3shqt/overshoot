namespace Overshoot;

public interface ITool
{
	bool CapturesControl => false;
	string Hint => "";
	/// <summary>When not null, shown as it is in place of every tool's hint.</summary>
	string HintOverride => null;
	bool IsDraggingLine => false;

	/// <summary>Undoes the innermost thing the tool is in the middle of. False when there is nothing to undo.</summary>
	bool TryStepBack();
	void ClosePanel() { }
	void Close();
}
