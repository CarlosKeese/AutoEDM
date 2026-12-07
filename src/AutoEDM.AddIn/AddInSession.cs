namespace AutoEDM.AddIn
{
    /// <summary>
    /// Estado da sessão do add-in: o Application do Solid Edge e o log desta sessão.
    /// Quem preenche é o <see cref="ElectrodeAddIn"/> (OnConnection/OnDisconnection); ribbon,
    /// ponte MCP e formulários só leem. Assim o ponto de entrada depende do resto do add-in,
    /// e não o contrário. <see cref="App"/> é <c>object</c> de propósito: todo uso é late binding.
    /// </summary>
    internal static class AddInSession
    {
        /// <summary>Application do Solid Edge (in-process); null fora de uma conexão.</summary>
        public static object App { get; set; }

        /// <summary>Caminho do arquivo de log desta sessão, para mostrar ao usuário em mensagens de erro.</summary>
        public static string LogPath { get; set; }
    }
}
