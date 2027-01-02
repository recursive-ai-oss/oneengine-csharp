using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

// What the cascade reads of the working tree: the store's columns as a Document indexed by slot, with nothing copied.
public sealed partial class MutableDocument
{
    // A Document of its own for each state of the tree: what matching and the cascade remember per document (positions, ancestor
    // names, inline declarations) then never outlives the tree it was read from. It is not marked live, so the ancestor filter
    // applies; it must be replaced after any change.
    internal Document CascadeDocument()
    {
        var arena = new Arena();
        FillArena(arena);
        (string publicId, string systemId) = DocumentDoctypeIds();
        var document = new Document(arena, _names, s_emptySource, _mode, _kind[0] == (byte)NodeKind.DocumentFragment, LiveDocumentElementSlot(), LiveDoctypeSlot(), publicId, systemId, [])
        {
            ScriptingEnabled = _scripting,
            SlotOrdered = true,
            ContentLanguage = _contentLanguage,
        };
        document.ManualSlotAssignments = _manualLists is { Count: > 0 } ? LiveManualAssignments() : null;
        return document;
    }

    internal ICustomElementProbe CascadeProbe => _probe ??= new DocumentProbe(this);

    // The host-fed element states, as nodes of the cascade's document.
    internal StyleContext CascadeContext(Document document, StyleContext context)
    {
        MutableNode focus = RecursiveAI.OneHtml.Events.Focus.FocusedElement(this);
        Node At(MutableNode n) => n.IsNull || !Alive(n.Key) || !IsConnectedSlot(n.Slot) ? default : document.GetNode(n.Slot);
        bool forms = _formStates is { Count: > 0 };
        if (focus.IsNull && _hover.IsNull && _active.IsNull && _target.IsNull && _targetCurrent.IsNull && !forms)
        {
            return context;
        }

        return context with
        {
            Focus = At(focus),
            Hover = At(_hover),
            Active = At(_active),
            Target = At(_target),
            TargetCurrent = At(_targetCurrent),
            FormState = forms ? BuildFormOverrides(document, null) : context.FormState,
        };
    }

    // The sheets set and adopted now, keyed by the nodes of the cascade's document.
    internal StyleSourceOptions CascadeSourceOptions(Document document, StyleSourceOptions options)
    {
        if (!_adoptedEver && !_ownEver)
        {
            return options;
        }

        return BuildStyleSourceOptions(options, _ownNow!, _adoptedNow!, key => Alive(key) ? document.GetNode((int)(uint)key) : default);
    }
}
