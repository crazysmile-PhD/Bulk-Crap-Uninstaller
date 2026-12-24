// --------------------------------------------------------------------------------------------------------------------
// <copyright file="SerializableDictionary.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using System.Xml.Serialization;

namespace NBug.Core.Util.Serialization
{
    [Serializable]
    [XmlRoot("dictionary")]
    public class SerializableDictionary<TKey, TValue> : Dictionary<TKey, TValue>, IXmlSerializable
    {




        public SerializableDictionary()
        {
        }

        public SerializableDictionary(IDictionary<TKey, TValue> dictionary)
        {
            if (dictionary == null)
            {
                throw new ArgumentNullException();
            }

            foreach (var pair in dictionary)
            {
                Add(pair.Key, pair.Value);
            }
        }

        public XmlSchema GetSchema()
        {
            return null;
        }

        public void ReadXml(XmlReader reader)
        {




            var inner = reader.ReadSubtree();

            var xElement = XElement.Load(inner);
            if (xElement.HasElements)
            {
                foreach (var element in xElement.Elements())
                {
                    Add((TKey) Convert.ChangeType(element.Name.ToString(), typeof (TKey)),
                        (TValue) Convert.ChangeType(element.Value, typeof (TValue)));
                }
            }

            inner.Close();

            if (!reader.IsEmptyElement)
                reader.ReadEndElement();
        }

        public void WriteXml(XmlWriter writer)
        {
            foreach (var key in Keys)
            {
                writer.WriteStartElement(key.ToString().Replace(" ", ""));

                if (this[key].GetType().IsSerializable)
                {

                    try
                    {
                        writer.WriteValue(this[key]);
                    }
                    catch (Exception)
                    {

                        writer.WriteValue(this[key].ToString());
                    }
                }
                else
                {


                    writer.WriteValue(this[key].ToString());
                }
                writer.WriteEndElement();
            }
        }
    }
}