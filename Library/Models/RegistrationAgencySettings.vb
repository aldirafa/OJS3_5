Imports System.Text.Json
Imports System.Text.Json.Serialization

Namespace Models

    ''' <summary>
    ''' The DOI registration agency of a journal, and the settings of the agency's plugin.
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' Which settings exist depends on the plugin, so they are kept in <see cref="Options"/>. When reading, the values
    ''' are <see cref="JsonElement"/>s; when writing, you can put any JSON-serializable value in it.
    ''' </para>
    ''' <para>
    ''' The OpenAPI document calls the two fixed properties <c>enabledRegistrationAgency</c> and
    ''' <c>automaticDeposit</c>. OJS 3.5.0-7 ignores those names: it answers 200 and saves nothing. This model uses the
    ''' names that OJS does save, <c>registrationAgency</c> and <c>automaticDoiDeposit</c>.
    ''' </para>
    ''' </remarks>
    ''' <example>
    ''' <code>
    ''' Await ojs.Contexts.UpdateRegistrationAgencyAsync(journalId, New RegistrationAgencySettings With {
    '''     .RegistrationAgency = "crossrefplugin", .AutomaticDoiDeposit = False}.
    '''     SetOption("depositorName", "Journal of Examples").
    '''     SetOption("depositorEmail", "editor@example.com"))
    ''' </code>
    ''' </example>
    Partial Public Class RegistrationAgencySettings

        ''' <summary>
        ''' The name of the agency's plugin, e.g. <c>crossrefplugin</c> or <c>dataciteplugin</c>. An empty string turns the
        ''' agency off. <c>Nothing</c> is not sent, and OJS then ignores <see cref="Options"/>.
        ''' </summary>
        ''' <example>
        ''' <code>
        ''' Dim off As New RegistrationAgencySettings With {.RegistrationAgency = ""}
        ''' </code>
        ''' </example>
        Public Property RegistrationAgency As String

        ''' <summary>Whether OJS deposits DOIs with the agency automatically. <c>Nothing</c> leaves it unchanged.</summary>
        ''' <example>
        ''' <code>
        ''' Dim manual As New RegistrationAgencySettings With {.RegistrationAgency = "", .AutomaticDoiDeposit = False}
        ''' </code>
        ''' </example>
        Public Property AutomaticDoiDeposit As Boolean?

        ''' <summary>The plugin's own settings, keyed by name. They can include the agency password.</summary>
        ''' <example>
        ''' <code>
        ''' Dim settings = New RegistrationAgencySettings With {.RegistrationAgency = "crossrefplugin"}.SetOption("testMode", True)
        ''' For Each name In settings.Options.Keys : Console.WriteLine(name) : Next
        ''' </code>
        ''' </example>
        <JsonExtensionData>
        Public Property Options As Dictionary(Of String, Object)

        ''' <summary>Sets a plugin setting and returns this instance, so calls can be chained.</summary>
        ''' <param name="name">The setting name, e.g. <c>depositorName</c>.</param>
        ''' <param name="value">The value; <c>Nothing</c> is sent as <c>null</c>.</param>
        ''' <example>
        ''' <code>
        ''' Dim settings = New RegistrationAgencySettings With {.RegistrationAgency = "crossrefplugin"}.
        '''     SetOption("depositorName", "Journal of Examples").
        '''     SetOption("testMode", True)
        ''' </code>
        ''' </example>
        Public Function SetOption(name As String, value As Object) As RegistrationAgencySettings
            ArgumentException.ThrowIfNullOrEmpty(name)
            If Options Is Nothing Then Options = New Dictionary(Of String, Object)()
            Options(name) = value
            Return Me
        End Function

        ''' <summary>Gets a plugin setting as text, or <c>Nothing</c> when it is missing or null.</summary>
        ''' <param name="name">The setting name.</param>
        ''' <example>
        ''' <code>
        ''' Dim settings = New RegistrationAgencySettings().SetOption("depositorName", "Journal of Examples")
        ''' Console.WriteLine(settings.GetString("depositorName"))
        ''' </code>
        ''' </example>
        Public Function GetString(name As String) As String
            Dim value As Object = Nothing
            If Options Is Nothing OrElse Not Options.TryGetValue(name, value) OrElse value Is Nothing Then Return Nothing
            If TypeOf value Is JsonElement Then
                Dim e = DirectCast(value, JsonElement)
                Select Case e.ValueKind
                    Case JsonValueKind.Null, JsonValueKind.Undefined : Return Nothing
                    Case JsonValueKind.String : Return e.GetString()
                    Case Else : Return e.GetRawText()
                End Select
            End If
            Return value.ToString()
        End Function

    End Class

End Namespace
