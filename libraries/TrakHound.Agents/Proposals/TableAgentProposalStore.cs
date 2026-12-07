// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using TrakHound.Clients;
using TrakHound.Clients.Services;
using TrakHound.Services;
using TrakHound.Services.Tables;
using TrakHound.Services.Tables.Attributes;

namespace TrakHound.Agents
{
    /// <summary>
    /// A Proposal as a row of the trakhound.agent_proposal Table
    /// </summary>
    [Table(TableName, SchemaName)]
    [TableIndex("ix_agent_proposal_status", "instance_id", "status", "created")]
    public class AgentProposalModel
    {
        public const string TableName = "agent_proposal";
        public const string SchemaName = "trakhound";


        [Column]
        [PrimaryKey]
        [NotNull]
        public string InstanceId { get; set; }

        [Column(Length = 64)]
        [PrimaryKey]
        [NotNull]
        public string Id { get; set; }

        [Column(Length = 255, Unicode = true)]
        public string AgentId { get; set; }

        [Column(Length = 255)]
        public string RunId { get; set; }

        [Column(Length = 64)]
        [NotNull]
        public string Tool { get; set; }

        [Column(Length = 20)]
        [NotNull]
        public string Access { get; set; }

        [Column(Length = TrakHoundTableColumnDefinition.MaxLength, Unicode = true)]
        public string Input { get; set; }

        /// <summary>
        /// The AgentEndpointCall as JSON
        /// </summary>
        [Column(Length = TrakHoundTableColumnDefinition.MaxLength, Unicode = true)]
        public string Endpoint { get; set; }

        [Column(Length = TrakHoundTableColumnDefinition.MaxLength, Unicode = true)]
        public string Reason { get; set; }

        [Column(Length = 20)]
        [NotNull]
        public string Status { get; set; }

        [Column]
        [NotNull]
        public DateTime Created { get; set; }

        [Column]
        [NotNull]
        public DateTime Expires { get; set; }

        [Column(Length = 255, Unicode = true)]
        public string DecidedBy { get; set; }

        [Column]
        public DateTime? Decided { get; set; }

        [Column(Length = TrakHoundTableColumnDefinition.MaxLength, Unicode = true)]
        public string Result { get; set; }

        /// <summary>
        /// A token set by the Decide that changed the row, so a Decide can tell it was the one that did
        /// </summary>
        [Column(Length = 64)]
        public string Decision { get; set; }
    }


    /// <summary>
    /// Keeps Proposals in the trakhound.agent_proposal Table of a Table Service, with "ansi" Table Requests, so they work on every Table Service
    /// that supports them. The agent's Function and the TrakHound.Agents.Api package share them through the same Table Service. Every row has
    /// the Instance's ID, so more than one Instance can share a database
    /// </summary>
    public class TableAgentProposalStore : IAgentProposalStore
    {
        private static readonly string _table = $"\"{AgentProposalModel.SchemaName}\".\"{AgentProposalModel.TableName}\"";
        private static readonly string _columns = string.Join(", ", TrakHoundTables.GetColumnNames<AgentProposalModel>().Select(o => $"\"{o}\""));
        private static readonly JsonSerializerOptions _json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly ITrakHoundClient _client;
        private readonly string _instanceId;
        private readonly string _routerId;
        private readonly SemaphoreSlim _createLock = new SemaphoreSlim(1, 1);
        private volatile bool _created;


        /// <param name="instanceId">The Instance's ID (ex. a Function's or Api's InstanceId)</param>
        /// <param name="routerId">The Service Router of the Table Service (null for the package's own)</param>
        public TableAgentProposalStore(ITrakHoundClient client, string instanceId, string routerId = null)
        {
            ArgumentNullException.ThrowIfNull(client);
            if (string.IsNullOrEmpty(instanceId)) throw new ArgumentException("The Instance ID is required", nameof(instanceId));

            _client = client;
            _instanceId = instanceId;
            _routerId = routerId;
        }


        public async Task Add(AgentProposal proposal, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(proposal);
            await EnsureTable(cancellationToken);

            var builder = new TrakHoundTableRequestBuilder();
            builder.AppendInsert(new[] { ToModel(proposal) });
            Check(await _client.Services.Tables.ExecuteNonQuery(builder.Build(), _routerId, cancellationToken), "Add the Proposal");
        }

        public async Task<AgentProposal> Get(string id, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return (await Read(id, cancellationToken))?.Proposal;
        }

        public async Task<IReadOnlyList<AgentProposal>> List(AgentProposalStatus? status = null, string agentId = null, int take = 100, CancellationToken cancellationToken = default)
        {
            await EnsureTable(cancellationToken);

            var parameters = new TrakHoundTableParameterCollection();
            parameters.Add("instanceId", _instanceId);
            parameters.Add("now", DateTime.UtcNow.ToUnixTime());
            parameters.Add("pending", AgentProposalStatus.Pending.ToString());

            var query = $"select {_columns} from {_table} where \"instance_id\" = @instanceId";

            // A Pending Proposal past its Expires time is Expired, without having been written as Expired
            switch (status)
            {
                case AgentProposalStatus.Pending:
                    query += " and \"status\" = @pending and \"expires\" > @now";
                    break;

                case AgentProposalStatus.Expired:
                    parameters.Add("status", AgentProposalStatus.Expired.ToString());
                    query += " and (\"status\" = @status or (\"status\" = @pending and \"expires\" <= @now))";
                    break;

                case not null:
                    parameters.Add("status", status.Value.ToString());
                    query += " and \"status\" = @status";
                    break;
            }

            if (agentId != null)
            {
                parameters.Add("agentId", agentId);
                query += " and \"agent_id\" = @agentId";
            }

            query += " order by \"created\" desc, \"id\"";

            var request = TrakHoundTableRequest.Ansi(query, parameters, 0, Math.Clamp(take, 1, 10_000));
            var models = Check(await _client.Services.Tables.ReadMultiple<AgentProposalModel>(request, routerId: _routerId, cancellationToken: cancellationToken), "List the Proposals");

            return models?.Select(ToProposal).ToList() ?? new List<AgentProposal>();
        }

        public async Task<AgentProposal> Decide(string id, AgentProposalStatus status, string decidedBy, DateTime decided, CancellationToken cancellationToken = default)
        {
            AgentProposals.CheckDecision(status);
            if (string.IsNullOrEmpty(id)) return null;
            await EnsureTable(cancellationToken);

            // Only a Pending, unexpired row changes, and the token shows whether this call changed it (another may have decided it first)
            var token = Guid.NewGuid().ToString("N");

            var parameters = new TrakHoundTableParameterCollection();
            parameters.Add("instanceId", _instanceId);
            parameters.Add("id", id);
            parameters.Add("status", status.ToString());
            parameters.Add("pending", AgentProposalStatus.Pending.ToString());
            parameters.Add("decidedBy", decidedBy);
            parameters.Add("decided", decided.ToUnixTime());
            parameters.Add("decision", token);

            var query = $"update {_table} set \"status\" = @status, \"decided_by\" = @decidedBy, \"decided\" = @decided, \"decision\" = @decision" +
                " where \"instance_id\" = @instanceId and \"id\" = @id and \"status\" = @pending and \"expires\" > @decided;";

            Check(await _client.Services.Tables.ExecuteNonQuery(TrakHoundTableRequest.AnsiWrite(query, parameters), _routerId, cancellationToken), "Decide the Proposal");

            var row = await Read(id, cancellationToken);
            return row?.Model.Decision == token ? row.Value.Proposal : null;
        }

        public async Task Update(AgentProposal proposal, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(proposal);
            await EnsureTable(cancellationToken);

            var parameters = new TrakHoundTableParameterCollection();
            parameters.Add("instanceId", _instanceId);
            parameters.Add("id", proposal.Id);
            parameters.Add("status", proposal.Status.ToString());
            parameters.Add("decidedBy", proposal.DecidedBy);
            parameters.Add("decided", proposal.Decided?.ToUnixTime());
            parameters.Add("result", proposal.Result);

            var query = $"update {_table} set \"status\" = @status, \"decided_by\" = @decidedBy, \"decided\" = @decided, \"result\" = @result" +
                " where \"instance_id\" = @instanceId and \"id\" = @id;";

            Check(await _client.Services.Tables.ExecuteNonQuery(TrakHoundTableRequest.AnsiWrite(query, parameters), _routerId, cancellationToken), "Update the Proposal");
        }


        private async Task<(AgentProposalModel Model, AgentProposal Proposal)?> Read(string id, CancellationToken cancellationToken)
        {
            await EnsureTable(cancellationToken);

            var parameters = new TrakHoundTableParameterCollection();
            parameters.Add("instanceId", _instanceId);
            parameters.Add("id", id);

            var request = TrakHoundTableRequest.Ansi($"select {_columns} from {_table} where \"instance_id\" = @instanceId and \"id\" = @id", parameters);
            var models = Check(await _client.Services.Tables.ReadMultiple<AgentProposalModel>(request, routerId: _routerId, cancellationToken: cancellationToken), "Get the Proposal");

            var model = models?.FirstOrDefault();
            return model != null ? (model, ToProposal(model)) : null;
        }

        // The Table is created once per store (ensuring it is cheap, but not free)
        private async Task EnsureTable(CancellationToken cancellationToken)
        {
            if (_created) return;

            await _createLock.WaitAsync(cancellationToken);
            try
            {
                if (_created) return;

                var builder = new TrakHoundTableRequestBuilder();
                builder.AppendEnsureTable<AgentProposalModel>();
                Check(await _client.Services.Tables.ExecuteNonQuery(builder.Build(), _routerId, cancellationToken), "Create the Proposals Table");

                _created = true;
            }
            finally
            {
                _createLock.Release();
            }
        }

        private AgentProposalModel ToModel(AgentProposal proposal) => new AgentProposalModel
        {
            InstanceId = _instanceId,
            Id = proposal.Id,
            AgentId = proposal.AgentId,
            RunId = proposal.RunId,
            Tool = proposal.Tool,
            Access = proposal.Access.ToString(),
            Input = proposal.Input,
            Endpoint = proposal.Endpoint != null ? JsonSerializer.Serialize(proposal.Endpoint, _json) : null,
            Reason = proposal.Reason,
            Status = proposal.Status.ToString(),
            Created = proposal.Created,
            Expires = proposal.Expires,
            DecidedBy = proposal.DecidedBy,
            Decided = proposal.Decided,
            Result = proposal.Result
        };

        private static AgentProposal ToProposal(AgentProposalModel model)
        {
            var proposal = new AgentProposal
            {
                Id = model.Id,
                AgentId = model.AgentId,
                RunId = model.RunId,
                Tool = model.Tool,
                Access = Enum.TryParse<AgentToolAccess>(model.Access, out var access) ? access : AgentToolAccess.Destructive,
                Input = model.Input,
                Endpoint = !string.IsNullOrEmpty(model.Endpoint) ? JsonSerializer.Deserialize<AgentEndpointCall>(model.Endpoint, _json) : null,
                Reason = model.Reason,
                Status = Enum.TryParse<AgentProposalStatus>(model.Status, out var status) ? status : AgentProposalStatus.Pending,
                Created = DateTime.SpecifyKind(model.Created, DateTimeKind.Utc),
                Expires = DateTime.SpecifyKind(model.Expires, DateTimeKind.Utc),
                DecidedBy = model.DecidedBy,
                Decided = model.Decided.HasValue ? DateTime.SpecifyKind(model.Decided.Value, DateTimeKind.Utc) : null,
                Result = model.Result
            };

            if (proposal.IsExpired(DateTime.UtcNow)) proposal.Status = AgentProposalStatus.Expired;
            return proposal;
        }

        private static void Check(TrakHoundServiceResponse response, string operation)
        {
            if (!response.Success) throw new InvalidOperationException($"{operation} failed ({response.StatusCode}){(string.IsNullOrEmpty(response.Message) ? "" : $" : {response.Message}")}");
        }

        private static T Check<T>(TrakHoundServiceResponse<T> response, string operation)
        {
            if (!response.Success) throw new InvalidOperationException($"{operation} failed ({response.StatusCode}){(string.IsNullOrEmpty(response.Message) ? "" : $" : {response.Message}")}");
            return response.Result;
        }
    }
}
