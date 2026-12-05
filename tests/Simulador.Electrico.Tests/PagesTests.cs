using Simulador.Electrico.Engine.Model;
using Xunit;

namespace Simulador.Electrico.Tests;

public sealed class PagesTests
{
    [Fact]
    public void Un_esquema_antiguo_se_abre_como_proyecto_de_una_hoja()
    {
        var old = Examples.DirectOnLine();
        old.Pages.Clear();
        foreach (var e in old.Elements) e.PageId = null;
        var json = old.ToJson().Replace("\"pages\": [],", "");

        var s = Schematic.FromJson(json);

        Assert.Single(s.Pages);
        Assert.Equal(PageKind.Schematic, s.Pages[0].Kind);
        Assert.All(s.Elements, e => Assert.Equal(s.Pages[0].Id, e.PageId));
    }

    [Fact]
    public void Paginas_portada_y_datos_del_proyecto_se_guardan()
    {
        var s = Examples.DirectOnLine().EnsurePages();
        var cover = s.EnsureCover();
        var second = new SchematicPage { Name = "Mando", Description = "Circuito de mando" };
        s.Pages.Add(second);
        s.Elements[0].PageId = second.Id;
        s.Project.Client = "Cliente de prueba";
        s.Project.Revision = "B";

        var back = Schematic.FromJson(s.ToJson());

        Assert.Equal(3, back.Pages.Count);
        Assert.Equal(PageKind.Cover, back.Pages[0].Kind);
        Assert.Equal(cover.Id, back.Pages[0].Id);
        Assert.Equal(3, back.PageNumber(second.Id));
        Assert.Equal(second.Id, back.Elements[0].PageId);
        Assert.Equal("Cliente de prueba", back.Project.Client);
        Assert.Equal("B", back.Project.Revision);
        Assert.Same(back.Pages[0], back.EnsureCover());
    }

    [Fact]
    public void Un_elemento_con_pagina_borrada_vuelve_a_la_primera_hoja_de_esquema()
    {
        var s = Examples.DirectOnLine().EnsurePages();
        s.EnsureCover();
        s.Elements[0].PageId = Guid.NewGuid();
        s.EnsurePages();
        Assert.Equal(s.Pages.First(p => p.Kind == PageKind.Schematic).Id, s.Elements[0].PageId);
    }
}
