package com.clerin.unity.remote

import java.io.File
import javax.xml.parsers.DocumentBuilderFactory
import org.junit.Assert.assertEquals
import org.junit.Test
import org.w3c.dom.Element

/** A text without a translation would appear in English among the others, and a wrong placeholder crashes the app. */
class TranslationTest {
    private fun texts(folder: String): Map<String, String> {
        val strings = DocumentBuilderFactory.newInstance().newDocumentBuilder().parse(File("src/main/res/$folder/strings.xml"))
            .getElementsByTagName("string")
        return (0 until strings.length).map { strings.item(it) as Element }
            .filter { it.getAttribute("translatable") != "false" }
            .associate { it.getAttribute("name") to it.textContent }
    }

    private fun placeholders(text: String) = Regex("%\\d\\$[a-z]").findAll(text).map { it.value }.sorted().toList()

    @Test
    fun everyLanguageHasEveryText() {
        val english = texts("values").mapValues { placeholders(it.value) }
        for (folder in listOf("values-ko", "values-ja", "values-zh"))
            assertEquals(folder, english, texts(folder).mapValues { placeholders(it.value) })
    }
}
