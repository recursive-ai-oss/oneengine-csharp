using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Xunit;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A scoped custom element registry used by a second document (HTML 4.13.4, the scoped document set).</summary>
public class ScopedRegistryCrossDocumentTests
{
    private sealed class Named(string name, List<MutableDocument> upgraded) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document)
        {
            upgraded.Add(document);
            return document.CustomElements.ConstructHtmlElement(this);
        }
    }

    [Fact]
    public void Define_upgrades_each_document_in_the_order_it_joined()
    {
        MutableDocument owner = MutableDocument.Parse("<body></body>");
        MutableDocument other = MutableDocument.CreateHtmlDocument();
        CustomElementRegistry registry = owner.CreateScopedCustomElementRegistry();
        MutableNode inOther = other.DocumentElement.AppendChild(other.CreateElement("a-b", ElementNamespace.Html, null, registry));
        MutableNode inOwner = owner.DocumentElement.AppendChild(owner.CreateElement("a-b", ElementNamespace.Html, null, registry));

        var upgraded = new List<MutableDocument>();
        registry.Define(new Named("a-b", upgraded));

        Assert.Equal([other, owner], upgraded);
        Assert.True(other.CustomElements.IsDefined(inOther));
        Assert.True(owner.CustomElements.IsDefined(inOwner));
        Assert.Same(registry, inOther.CustomElementRegistry);
    }

    [Fact]
    public void Initialize_and_insertion_work_in_another_document()
    {
        MutableDocument owner = MutableDocument.Parse("<body></body>");
        MutableDocument other = MutableDocument.CreateHtmlDocument();
        CustomElementRegistry registry = owner.CreateScopedCustomElementRegistry();
        var upgraded = new List<MutableDocument>();
        registry.Define(new Named("a-b", upgraded));
        MutableNode element = other.DocumentElement.AppendChild(other.CreateElement("a-b"));
        Assert.Empty(upgraded);

        registry.Initialize(element);

        Assert.Equal([other], upgraded);
        MutableNode made = other.CreateElement("a-b", ElementNamespace.Html, null, registry);
        other.DocumentElement.AppendChild(made);
        Assert.True(other.CustomElements.IsDefined(made));
    }

    [Fact]
    public void A_global_registry_serves_its_own_document_only()
    {
        MutableDocument owner = MutableDocument.Parse("<body></body>");
        MutableDocument other = MutableDocument.Parse("<body></body>");

        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => owner.CustomElements.Initialize(other.DocumentElement)).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => other.CreateElement("a-b", ElementNamespace.Html, null, owner.CustomElements)).Kind);
    }

    private sealed class Adoptee(List<string> heard) : CustomElementDefinition("a-b")
    {
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Adopted;

        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

        public override void Adopted(MutableNode element, MutableDocument oldDocument, MutableDocument newDocument) => heard.Add(element.GetAttribute("id")!);
    }

    [Fact]
    public void Adoption_visits_a_shadow_tree_before_the_light_children()
    {
        MutableDocument d = MutableDocument.Parse("<body><a-b id=host><a-b id=light></a-b></a-b></body>");
        var heard = new List<string>();
        d.CustomElements.Define(new Adoptee(heard));
        MutableNode host = d.DocumentElement.QuerySelector("#host");
        host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)).SetInnerHtml("<a-b id=shadow></a-b>");

        MutableDocument other = MutableDocument.CreateHtmlDocument();
        other.ShareCustomElementReactions(d);
        using (d.CustomElements.EnterReactionsScope())
        {
            other.AdoptNode(host);
        }

        Assert.Equal(["host", "shadow", "light"], heard);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference UseOnce(MutableDocument user)
    {
        MutableDocument owner = MutableDocument.Parse("<body></body>");
        CustomElementRegistry registry = owner.CreateScopedCustomElementRegistry();
        user.Release(user.CreateElement("a-b", ElementNamespace.Html, null, registry));
        return new WeakReference(owner);
    }

    [Fact]
    public void A_document_that_used_a_registry_does_not_keep_its_document_alive()
    {
        MutableDocument user = MutableDocument.Parse("<body></body>");
        WeakReference owner = UseOnce(user);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(owner.IsAlive);
        GC.KeepAlive(user);
    }
}
