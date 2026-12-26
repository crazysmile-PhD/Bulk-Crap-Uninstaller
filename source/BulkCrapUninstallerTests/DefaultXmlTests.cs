using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class DefaultXmlTests
{
    private const string Model = """
        <?xml version="1.0" encoding="UTF-8" ?>

        <NotepadPlus modelDate="20250101">
            <!-- shipped comment -->
            <Languages>
                <Keywords name="list">one two</Keywords>
                <Keywords name="empty"></Keywords>
            </Languages>
        </NotepadPlus>
        """;

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-default-xml-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private bool Matches(string model, string profile)
    {
        var template = Path.Combine(_root.FullName, "langs.model.xml");
        var userFile = Path.Combine(_root.FullName, "langs.xml");
        File.WriteAllText(template, model);
        File.WriteAllText(userFile, profile);
        return DefaultXml.Matches(template, userFile);
    }

    [TestMethod]
    public void AcceptsDefaultXmlWithGeneratedDateIndentationAndEmptyTags()
    {
        const string generated = """
            <?xml version="1.0" encoding="UTF-8"?>
            <NotepadPlus modelDate="20250101" modelFileLastModifiedDate="20240229">
              <!-- shipped comment -->
              <Languages><Keywords name="list">one two</Keywords><Keywords name="empty" /></Languages>
            </NotepadPlus>
            """;
        Assert.IsTrue(Matches(Model, Model));
        Assert.IsTrue(Matches(Model, generated));
        Assert.IsFalse(Matches(generated, Model));
    }

    [TestMethod]
    [DataRow("20250101", "20250102")]
    [DataRow("one two", "one  two")]
    [DataRow("one two", "one two ")]
    [DataRow("one two", "<![CDATA[one two]]>")]
    [DataRow("<!-- shipped comment -->", "<!-- personal note -->")]
    [DataRow("<Languages>", "<Languages modelFileLastModifiedDate='20250101'>")]
    [DataRow("</Languages>", "<Custom/></Languages>")]
    [DataRow("</NotepadPlus>", "</NotepadPlus><?note personal?>")]
    [DataRow("name=\"empty\">", "name=\"empty\"> ")]
    [DataRow("name=\"list\"", "name=\"mine\"")]
    [DataRow("<NotepadPlus ", "<NotepadPlus modelFileLastModifiedDate='20250229' ")]
    [DataRow("<NotepadPlus ", "<NotepadPlus modelFileLastModifiedDate='2025-01-01' ")]
    public void RejectsChangesToContentOrMetadata(string original, string change)
    {
        Assert.IsFalse(Matches(Model, Model.Replace(original, change, StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("<NotepadPlus>text <A/> </NotepadPlus>")]
    [DataRow("<NotepadPlus xml:space='preserve'><A/> </NotepadPlus>")]
    [DataRow("<NotepadPlus><A/>\u00a0 </NotepadPlus>")]
    public void PreservesMeaningfulSpacing(string model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Assert.IsFalse(Matches(model, model.Replace(" </NotepadPlus>", "</NotepadPlus>", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<WrongRoot/>")]
    [DataRow("<NotepadPlus>")]
    [DataRow("<!DOCTYPE NotepadPlus [<!ENTITY note 'word'>]><NotepadPlus>&note;</NotepadPlus>")]
    public void RejectsUnsupportedDocumentsEvenWhenIdentical(string xml)
    {
        Assert.IsFalse(Matches(xml, xml));
    }

    [TestMethod]
    public void RejectsMissingOversizedOrDeeplyNestedFiles()
    {
        var missing = Path.Combine(_root.FullName, "missing.xml");
        Assert.IsFalse(DefaultXml.Matches(missing, missing));
        var oversized = "<NotepadPlus>" + new string('x', 2 * 1024 * 1024) + "</NotepadPlus>";
        Assert.IsFalse(Matches(oversized, oversized));
        var nested = "<A/>";
        for (var i = 0; i < 80; i++) nested = "<A>" + nested + "</A>";
        nested = "<NotepadPlus>" + nested + "</NotepadPlus>";
        Assert.IsFalse(Matches(nested, nested));
    }
}
